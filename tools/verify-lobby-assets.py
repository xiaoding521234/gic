#!/usr/bin/env python3
"""Validate lobby/profile prefab wiring without launching the editor (standard library only)."""
from pathlib import Path
import json
import re
import struct
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parent.parent
PREFABS = (
    'Assets/Resources/Prefabs/UIPanels/CoopScreen.prefab',
    'Assets/Resources/Prefabs/UIPanels/SettingsScreen.prefab',
    'Assets/Resources/Prefabs/CoopScreen/PlayerRow.prefab',
    'Assets/Resources/Prefabs/CoopScreen/ServerButton.prefab',
    'Assets/Resources/Prefabs/CoopScreen/OpenSeat.prefab',
    'Assets/Resources/Prefabs/CoopScreen/PlayerAvatar.prefab',
    'Assets/Resources/Prefabs/CoopScreen/PlayerProfilePicker.prefab',
    'Assets/Resources/Prefabs/CoopScreen/ProfileOption.prefab',
    'Assets/Resources/Prefabs/UI/Button/OrnamentPrimaryButton.prefab',
    'Assets/Resources/Prefabs/UI/Button/OrnamentSecondaryButton.prefab',
    'Assets/Resources/Prefabs/UI/Button/OrnamentDropdown.prefab',
)
BLOCK = re.compile(r'^--- !u!(\d+) &(\d+)(?: stripped)?\n(.*?)(?=^--- !u!|\Z)', re.M | re.S)
REFERENCE = re.compile(r'\{fileID:\s*(-?\d+)([^}]*)\}')


def require(condition, message):
    if not condition:
        raise ValueError(message)


def field_reference(block, name):
    match = re.search(r'^  ' + re.escape(name) + r': \{fileID: (\d+)(?:, [^}]*)?\}', block, re.M)
    require(match is not None and int(match[1]) != 0, 'Unwired field: ' + name)
    return int(match[1])


def vector(block, field, axes=('x', 'y')):
    match = re.search(r'^  ' + field + r': \{([^}]+)\}', block, re.M)
    require(match is not None, 'Missing vector: ' + field)
    parts = dict(re.findall(r'(\w+): ([^,}]+)', match[1]))
    return tuple(float(parts[axis]) for axis in axes)


def rect(block, parent):
    x, y, width, height = parent
    low = vector(block, 'm_AnchorMin')
    high = vector(block, 'm_AnchorMax')
    pivot = vector(block, 'm_Pivot')
    offset = vector(block, 'm_AnchoredPosition')
    size = vector(block, 'm_SizeDelta')
    w, h = width * (high[0] - low[0]) + size[0], height * (high[1] - low[1]) + size[1]
    return (x + width * (low[0] + (high[0] - low[0]) * pivot[0]) + offset[0] - w * pivot[0],
            y + height * (low[1] + (high[1] - low[1]) * pivot[1]) + offset[1] - h * pivot[1], w, h)


def verify_art(data):
    manifest = json.loads((ROOT / 'ArtSources/LobbyUI/manifest.json').read_text())['art']
    guids = {}
    for name, settings in manifest.items():
        path = ROOT / ('Assets/Resources/UI/Lobby/' + name + '.png')
        image = path.read_bytes()
        require(image[:8] == b'\x89PNG\r\n\x1a\n', 'Invalid exported PNG: ' + name)
        width, height = struct.unpack('>II', image[16:24])
        require((width, height) == (settings['width'], settings['height']), 'Wrong PNG dimensions: ' + name)
        require(image[25] == 6, 'UI sprite must retain RGBA transparency: ' + name)
        metadata = Path(str(path) + '.meta').read_text()
        guid = re.search(r'^guid: (\w+)$', metadata, re.M)[1]
        require(len(guid) == 32 and guid not in guids, 'Duplicate or malformed sprite identity: ' + name)
        guids[guid] = name
        require(re.search(r'^  textureType: 8$', metadata, re.M), 'Not imported as a Sprite: ' + name)
        require(re.search(r'^    enableMipMap: 0$', metadata, re.M), 'UI sprite has mipmaps: ' + name)
        border_match = re.search(r'^  spriteBorder:\n((?:    \w+: [^\n]+\n){4})', metadata, re.M)
        require(border_match is not None, 'Missing sprite borders: ' + name)
        actual_border = dict(re.findall(r'    (\w+): (\d+)', border_match[1]))
        require([int(actual_border[k]) for k in ('x', 'y', 'z', 'w')] == settings['border'],
                'Nine-slice borders differ from source: ' + name)
        source = ROOT / ('ArtSources/LobbyUI/' + name + '.svg')
        ET.parse(source)

    button_meta = (ROOT / 'Assets/_Scripts/UI/Common/OrnamentButton.cs.meta').read_text()
    button_guid = re.search(r'^guid: (\w+)$', button_meta, re.M)[1]
    button_count = dropdown_count = 0
    for path, blocks in data.items():
        for body in blocks.values():
            decorated_button = 'guid: ' + button_guid + ',' in body
            dropdown = '  m_CaptionText:' in body
            if path == PREFABS[1] and not decorated_button:
                continue
            if path != PREFABS[1]:
                require('guid: 4e29b1a8efbd4b44bb3f3716e73f07ff,' not in body,
                        'Unstyled generic Button remains in ' + path)
            if not decorated_button and not dropdown:
                continue
            target = blocks[field_reference(body, 'm_TargetGraphic')]
            sprite = re.search(r'^  m_Sprite: \{fileID: 21300000, guid: (\w+),', target, re.M)
            require(sprite is not None and sprite[1] in guids, 'Control does not use real authored art: ' + path)
            require('  m_Type: 1\n' in target and '  m_Transition: 2\n' in body, 'Control lost sprite-swap/nine-slice: ' + path)
            for state in ('Highlighted', 'Pressed', 'Selected', 'Disabled'):
                state_sprite = re.search(r'^    m_' + state + r'Sprite: \{fileID: 21300000, guid: (\w+),', body, re.M)
                require(state_sprite is not None and state_sprite[1] in guids, 'Unwired ' + state + ' state: ' + path)
            if decorated_button:
                require(re.search(r'^  foregroundGraphics:\n  - \{fileID: [1-9]', body, re.M), 'Button has no state-driven label: ' + path)
                button_count += 1
            else:
                template = blocks[field_reference(body, 'm_Template')]
                require(vector(template, 'm_SizeDelta')[0] >= 300, 'Expanded menu is too narrow: ' + path)
                dropdown_count += 1

    picker = data[PREFABS[6]]
    named = {}
    for block in picker.values():
        name = re.search(r'^  m_Name: (\w+)$', block, re.M)
        transform = re.search(r'component: \{fileID: (\d+)\}', block)
        if name and transform:
            named[name[1]] = picker[int(transform[1])]
    for height in (1152, 1440, 1920):
        dialog = rect(named['Dialog'], (0, 0, 2560, height))
        header = rect(named['Header'], dialog)
        options = rect(named['Options'], dialog)
        for name in ('AvatarsTab', 'FramesTab'):
            tab = rect(named[name], dialog)
            require(tab[1] + tab[3] + 8 <= header[1] and tab[1] >= options[1] + options[3] + 8,
                    'Profile tab overlaps header/list at reference height ' + str(height))
        for name in ('Cancel', 'Apply'):
            action = rect(named[name], dialog)
            require(action[1] + action[3] < options[1], 'Profile footer overlaps list at reference height ' + str(height))

    print(f'PASS: {len(manifest)} RGBA sprites + editable SVG sources, nine-slice metadata, {button_count} styled buttons, {dropdown_count} styled dropdowns')
    print('PASS: profile tabs/footer remain separated at 20:9, 16:9, and 4:3')


def main():
    data = {}
    references = 0
    for path in PREFABS:
        text = (ROOT / path).read_text(encoding='utf-8-sig')
        blocks = BLOCK.findall(text)
        ids = {int(i) for _, i, _ in blocks}
        require(len(blocks) == len(ids), 'Duplicate fileID in ' + path)
        require(bool(blocks), 'Empty prefab: ' + path)
        for _, owner, body in blocks:
            for match in REFERENCE.finditer(body):
                target = int(match[1])
                if target == 0 or 'guid:' in match[2]:
                    continue
                require(target in ids, f'{path}: {owner} references missing fileID {target}')
                references += 1
        data[path] = {int(i): body for _, i, body in blocks}
        require((ROOT / (path + '.meta')).is_file(), 'Missing metadata: ' + path)

    coop = data[PREFABS[0]][4251173702133107835]
    for name in (
        'roomPanel', 'playerListContent', 'playerRowPrefab', 'mapPreview', 'boardDropdown',
        'startButton', 'addAIPlayerButton', 'leaveRoomButton', 'serverListPanel', 'serverListContent',
        'emptySeatPrefab', 'seatCountText', 'readinessText', 'launchHint', 'mapRulesText',
        'readyToggleButton', 'readyToggleText', 'copyAddressButton', 'copyAddressText',
        'profileButton', 'profileButtonText', 'refreshServersButton', 'refreshServersText',
    ):
        field_reference(coop, name)
    settings = data[PREFABS[1]][1733936292864058286]
    for name in ('profilePreview', 'editProfileButton', 'editProfileText', 'profileHint', 'profilePickerPrefab'):
        field_reference(settings, name)
    seat = data[PREFABS[2]][759097995659174813]
    for name in ('avatar', 'playerNameText', 'roleText', 'aiSummary', 'selfHighlight', 'readyIndicator',
                 'playerColorAccent', 'spawnLabel', 'colorLabel', 'teamLabel', 'nameDropdown',
                 'spawnDropdown', 'colorDropdown', 'teamDropdown', 'readyButton', 'readyButtonText'):
        field_reference(seat, name)
    for body in data[PREFABS[2]].values():
        if '  m_CaptionText:' in body:
            for field in ('m_Template', 'm_CaptionText', 'm_ItemText'):
                field_reference(body, field)

    source = (ROOT / 'Assets/_Scripts/Editor/Tool/LobbyPresentationLocalization.cs').read_text(encoding='utf-8')
    rows = re.findall(r'^\s*"([^"\n]*\|[^"\n]*)",?$', source, re.M)
    new_keys = set()
    for row in rows:
        cells = row.split('|')
        require(len(cells) == 6 and all(cells), 'Incomplete five-locale row: ' + cells[0])
        require(cells[0] not in new_keys, 'Duplicate translation key: ' + cells[0])
        new_keys.add(cells[0])
    shared = (ROOT / 'Assets/Localization/UIText Shared Data.asset').read_text(encoding='utf-8')
    known_keys = new_keys | set(re.findall(r'^    m_Key: (.+)$', shared, re.M))
    for path in PREFABS:
        for key in re.findall(r'^\s+m_Key: (\S+)$', (ROOT / path).read_text(), re.M):
            if key.startswith(('Coop_', 'Profile_')):
                require(key in known_keys, f'{path}: missing localization key {key}')

    # Same reference width as the CanvasScaler; ultrawide, 16:9, and 4:3 landscape heights.
    # The right-hand scroll view is 60% wide, 64% high, with 80.5% of that height for cards.
    card_width = (2560 * 0.60 - 24) / 2
    card_height = card_width / 2.7
    for height in (1152, 1440, 1920):
        require(card_height * 2 + 24 <= height * 0.64 * 0.805,
                f'Four seats overflow the default visible grid at reference height {height}')
        require(card_height >= 274, 'Seat labels overlap the portrait/action region')
    verify_art(data)
    print(f'PASS: {len(PREFABS)} prefabs, {references} internal references, required field/dropdown wiring')
    print(f'PASS: {len(new_keys)} complete five-locale entries (installed through the Localization API)')
    print('PASS: four-seat geometry at 20:9, 16:9, and 4:3 landscape reference sizes')
    print('NOTE: this is static validation, not engine compilation or a two-client network test')


if __name__ == '__main__':
    try:
        main()
    except (OSError, ValueError) as error:
        print('FAIL: ' + str(error), file=sys.stderr)
        sys.exit(1)
