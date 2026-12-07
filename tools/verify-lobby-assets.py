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


def named_rect(blocks, name):
    ids = []
    for body in blocks.values():
        if re.search(r'^  m_Name: ' + re.escape(name) + r'$', body, re.M):
            transform = re.search(r'^  - component: \{fileID: (\d+)\}', body, re.M)
            if transform:
                ids.append(int(transform[1]))
    require(len(ids) == 1, 'Missing or ambiguous RectTransform: ' + name)
    return ids[0]


def child_rect(blocks, target, root, bounds):
    if target == root:
        return bounds
    parent = field_reference(blocks[target], 'm_Father')
    return rect(blocks[target], child_rect(blocks, parent, root, bounds))


def inside(box, bounds):
    x, y, w, h = box
    bx, by, bw, bh = bounds
    return w > 0 and h > 0 and bx <= x and by <= y and x + w <= bx + bw + 1e-6 and y + h <= by + bh + 1e-6


def scalar(block, name):
    match = re.search(r'^\s+' + re.escape(name) + r': (-?\d+(?:\.\d+)?)$', block, re.M)
    require(match is not None, 'Missing scalar: ' + name)
    return float(match[1])


def layout_component(blocks, transform, field):
    owner = field_reference(blocks[transform], 'm_GameObject')
    matches = [block for block in blocks.values() if f'm_GameObject: {{fileID: {owner}}}' in block and f'{field}:' in block]
    require(len(matches) == 1, f'Missing or ambiguous layout field: {field} on {owner}')
    return matches[0]


def verify_map_card(blocks, coop):
    cover = blocks[field_reference(coop, 'mapCover')]
    tactical = blocks[field_reference(coop, 'mapPreview')]
    card = rect(blocks[named_rect(blocks, 'BattlefieldCard')], (0, 0, 590, 754))
    cover_rect = rect(blocks[named_rect(blocks, 'MapCover')], card)
    tactical_rect = rect(blocks[named_rect(blocks, 'MapPreview')], card)
    require(cover_rect == tactical_rect, 'Cover and tactical map must use the same card viewport')
    layout_component(blocks, named_rect(blocks, 'MapCover'), 'm_Softness')
    photo = blocks[field_reference(cover, 'positionImage')]
    video = blocks[field_reference(cover, 'videoStill')]
    require('m_Sprite: {fileID: 0}' in photo and 'm_Texture: {fileID: 0}' in video,
            'Room cover should have no preassigned artwork')
    require(all('m_Enabled: 0' in graphic and 'm_RaycastTarget: 0' in graphic for graphic in (photo, video)),
            'Unloaded cover must stay hidden and non-interactive')
    badge = blocks[field_reference(cover, 'coverBadge')]
    toggle = blocks[field_reference(blocks[field_reference(coop, 'mapViewButton')], 'm_GameObject')]
    loading = blocks[field_reference(cover, 'loadingIndicator')]
    require(all('m_IsActive: 0' in body for body in (badge, toggle, loading)), 'Unloaded cover art and controls should start hidden')
    opacity = blocks[field_reference(cover, 'opacity')]
    require(scalar(opacity, 'm_Alpha') == scalar(opacity, 'm_BlocksRaycasts') == 0, 'The cover must fade without intercepting input')
    layers = blocks[named_rect(blocks, 'BattlefieldCard')]
    require(layers.index(f'  - {{fileID: {named_rect(blocks, "MapPreview")}}}')
            < layers.index(f'  - {{fileID: {named_rect(blocks, "MapCover")}}}'),
            'The tactical view must remain underneath the cover during the crossfade')
    terrain = blocks[field_reference(tactical, 'terrain')]
    require('m_Texture: {fileID: 0}' in terrain and 'a: 1}' in terrain, 'Tactical terrain must be supplied at runtime and visible')
    board = field_reference(tactical, 'board')
    markers = field_reference(tactical, 'markers')
    terrain_rect = named_rect(blocks, 'PreviewImage')
    require(field_reference(blocks[markers], 'm_Father') == field_reference(blocks[terrain_rect], 'm_Father') == board,
            'Map pixels and spawn pins must share the same fitted board')
    require(rect(blocks[markers], (0, 0, 250, 100)) == rect(blocks[terrain_rect], (0, 0, 250, 100)),
            'Map pixels and spawn pins must have identical anchors')
    field_reference(tactical, 'boardSize')
    viewport = rect(blocks[named_rect(blocks, 'TacticalViewport')], tactical_rect)
    for name in ('TacticalTitle', 'LandLegend', 'WaterLegend', 'SpawnLegend', 'BoardSize'):
        x, _, w, _ = rect(blocks[named_rect(blocks, name)], tactical_rect)
        require(x + w <= viewport[0] or x >= viewport[0] + viewport[2], name + ' overlaps the tactical map')
    print('PASS: anchor cover and tactical map share a viewport, with aligned pins and clear legends')


def verify_seat_summary(seats, card_w, card_h):
    root = named_rect(seats, 'PlayerRow')
    summary = named_rect(seats, 'SeatSummary')
    bounds = (0, 0, card_w, card_h)
    summary_box = child_rect(seats, summary, root, bounds)
    name_box = child_rect(seats, named_rect(seats, 'PlayerName'), root, bounds)
    require(inside(summary_box, bounds) and summary_box[1] + summary_box[3] <= name_box[1],
            'Seat summary overlaps the player name or extends outside the tile')
    for name in ('Spawn', 'Team'):
        column_box = child_rect(seats, named_rect(seats, name + 'Summary'), root, bounds)
        icon = child_rect(seats, named_rect(seats, name + 'Glyph'), root, bounds)
        value = child_rect(seats, named_rect(seats, name + 'Value'), root, bounds)
        require(inside(icon, column_box) and inside(value, column_box) and icon[0] + icon[2] <= value[0],
                name + ' icon or value overlaps its adjacent column')
    color_box = child_rect(seats, named_rect(seats, 'ColorSummary'), root, bounds)
    swatch = child_rect(seats, named_rect(seats, 'SeatColorSwatch'), root, bounds)
    require(inside(swatch, color_box) and swatch[2] >= color_box[2] * .75 and swatch[3] >= color_box[3] * .65,
            'Player color needs to fill most of its column')
    require(not any(re.search(r'^  m_Name: (SpawnCaption|TeamCaption|ColorCaption|ColorValue)$', body, re.M)
                    for body in seats.values()), 'Text captions still appear in the seat summary')


def verify_seat_actions(blocks, coop):
    overlay = named_rect(blocks, 'SeatActionsOverlay')
    room = named_rect(blocks, 'RoomPanel')
    require(field_reference(blocks[overlay], 'm_Father') == room, 'Seat menu is under the scrolling/clipped grid')
    action = blocks[field_reference(coop, 'seatActions')]
    require(field_reference(action, 'menu') == named_rect(blocks, 'SeatActionsMenu'), 'Menu is not anchored to the overlay')
    require(scalar(blocks[field_reference(action, 'fade')], 'm_Alpha') == 0, 'Seat menu must fade from zero')
    for field in ('kick', 'remind', 'kickLabel', 'remindLabel'):
        field_reference(action, field)
    overlay_go = blocks[field_reference(blocks[overlay], 'm_GameObject')]
    require('m_IsActive: 0' in overlay_go, 'Seat menu blocks the room by default')


def verify_room_geometry(blocks, seats, open_seats, coop):
    header = named_rect(blocks, 'Header')
    room = named_rect(blocks, 'RoomWidth')
    finder = named_rect(blocks, 'DiscoveryWidth')
    left = named_rect(blocks, 'BattlefieldColumn')
    right = named_rect(blocks, 'ReadyArea')
    search_card = named_rect(blocks, 'RoomsCard')
    zone = named_rect(blocks, 'ReadyZone')
    zone_layout = layout_component(blocks, zone, 'm_ChildControlWidth')
    right_layout = layout_component(blocks, right, 'm_ChildControlWidth')
    items = field_reference(coop, 'playerListContent')
    grid = layout_component(blocks, items, 'm_CellSize')
    grid_behaviour = layout_component(blocks, items, 'fixedCardHeight')
    columns = int(scalar(grid, 'm_ConstraintCount'))
    gap_x, gap_y = vector(grid, 'm_Spacing')
    card_h = scalar(grid_behaviour, 'fixedCardHeight')
    size_h = lambda name: scalar(layout_component(blocks, named_rect(blocks, name), 'm_PreferredHeight'), 'm_PreferredHeight')
    grid_h = size_h('PlayerSeatScroll')
    require(columns == 4 and grid_h == 2 * card_h + gap_y, 'Ready-area viewport must fit two rows of four tiles')
    zone_h = (size_h('ReadyZoneHeading') + grid_h + size_h('SeatTactics')
              + scalar(zone_layout, 'm_Top') + scalar(zone_layout, 'm_Bottom'))
    status_h = size_h('RoomStatus')
    status_offset = zone_h + scalar(right_layout, 'm_Spacing')
    tactics = named_rect(blocks, 'TacticalFields')
    field_order = [named_rect(blocks, name + 'Field') for name in ('Spawn', 'Team', 'Color', 'SeatRole')]
    children = re.findall(r'^  - \{fileID: (\d+)\}$', blocks[tactics], re.M)
    require(list(map(int, children)) == field_order, 'Tactical fields must follow spawn, team, color, readiness order')
    for canvas_w, canvas_h in ((2688, 1152), (2560, 1152), (2560, 1440), (2560, 1920)):
        viewport = (0, 0, canvas_w, canvas_h)
        room_box = rect(blocks[room], viewport)
        finder_box = rect(blocks[finder], viewport)
        header_box = rect(blocks[header], viewport)
        left_box = rect(blocks[left], room_box)
        right_box = rect(blocks[right], room_box)
        search_box = rect(blocks[search_card], finder_box)
        actions = [body for body in blocks.values() if body.startswith('GameObject:') and 'm_Name: FooterActions\n' in body]
        footers = {}
        for body in actions:
            transform = blocks[int(re.search(r'^  - component: \{fileID: (\d+)\}', body, re.M)[1])]
            parent = field_reference(transform, 'm_Father')
            footers[parent] = rect(transform, room_box if parent == room else finder_box)
        require(len(footers) == 2, 'Room and browser each need their own footer')
        require(left_box[0] + left_box[2] < right_box[0], 'Map and lobby columns overlap')
        require(header_box[1] >= max(left_box[1] + left_box[3], right_box[1] + right_box[3], search_box[1] + search_box[3]), 'Content overlaps header')
        status_bottom = right_box[1] + right_box[3] - status_offset - status_h
        require(min(status_bottom, left_box[1]) > footers[room][1] + footers[room][3], 'Room content overlaps footer')
        require(search_box[1] > footers[finder][1] + footers[finder][3], 'Finder content overlaps footer')
        width = right_box[2] - scalar(zone_layout, 'm_Left') - scalar(zone_layout, 'm_Right')
        field_bounds = (0, 0, width, size_h('SeatTactics'))
        field_boxes = [rect(blocks[field], field_bounds) for field in field_order]
        require(all(inside(box, field_bounds) for box in field_boxes)
                and all(a[0] + a[2] <= b[0] for a, b in zip(field_boxes, field_boxes[1:])),
                'Tactical fields must fit in the same visual order as the seat summary')
        card_w = (width - gap_x * (columns - 1)) / columns
        verify_seat_summary(seats, card_w, card_h)
        for table, names in ((seats, ('PlayerAvatar', 'TitleRibbon', 'PlayerName', 'HostBadge', 'MoreSeatActions',
                                     'ReadyIndicator', 'WaitingIndicator')),
                             (open_seats, ('FreeSlot', 'OpenSlotLabel', 'Unavailable'))):
            for name in names:
                px, py, pw, ph = rect(table[named_rect(table, name)], (0, 0, card_w, card_h))
                require(0 <= px and px + pw <= card_w and 0 <= py and py + ph <= card_h, name + ' overflows its tile')
    print('PASS: four-by-two lobby grid, seat settings and both footers at 21:9, 20:9, 16:9 and 4:3')
    print('PASS: seat spawn, team and color summary stays clear of avatar/name and adjacent fields')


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
        right = options[0] - 1
        for name in ('AvatarsTab', 'FramesTab', 'TitlesTab'):
            tab = rect(named[name], dialog)
            require(tab[1] + tab[3] + 8 <= header[1] and tab[1] >= options[1] + options[3] + 8,
                    'Profile tab overlaps header/list at reference height ' + str(height))
            require(tab[0] > right and tab[0] + tab[2] <= options[0] + options[2], 'Profile tabs overlap or exceed the list width')
            right = tab[0] + tab[2]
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
        'screenTitle', 'seatSettings', 'mapCover', 'mapViewButton', 'mapViewText',
    ):
        field_reference(coop, name)
    settings = data[PREFABS[1]][1733936292864058286]
    for name in ('profilePreview', 'editProfileButton', 'editProfileText', 'profileHint', 'profilePickerPrefab'):
        field_reference(settings, name)
    seat = data[PREFABS[2]][759097995659174813]
    for name in ('seatButton', 'avatar', 'playerNameText', 'titleText', 'hostBadge', 'readyIndicator',
                 'waitingIndicator', 'selectedAccent', 'spawnText', 'teamText', 'colorSwatch', 'moreButton'):
        field_reference(seat, name)
    for name in ('titleTab', 'titleTabText', 'titleTabSelected', 'selectedTitle'):
        field_reference(data[PREFABS[6]][100102], name)
    room = data[PREFABS[0]]
    ready_button = room[field_reference(coop, 'readyToggleButton')]
    require('m_IsActive: 0' in room[field_reference(ready_button, 'm_GameObject')], 'Ready button should appear only for guests')
    tactics = data[PREFABS[0]][field_reference(coop, 'seatSettings')]
    for name in ('fields', 'selectionLabel', 'seatStatus', 'aiSummary', 'colorSwatch',
                 'spawnDropdown', 'colorDropdown', 'teamDropdown', 'manageDropdown'):
        field_reference(tactics, name)
    vacancy = next(body for body in data[PREFABS[4]].values() if '  closedVisual:' in body)
    for name in ('addButton', 'openVisual', 'closedVisual'):
        field_reference(vacancy, name)

    dropdown_count = 0
    localized_owners = set()
    for body in data[PREFABS[0]].values():
        if '  m_CaptionText:' in body:
            dropdown_count += 1
            for field in ('m_Template', 'm_CaptionText', 'm_ItemText'):
                field_reference(body, field)
        if '  optionEntries:' in body:
            owner = field_reference(body, 'm_GameObject')
            require(owner not in localized_owners, 'Multiple LocalizedDropdown components on one field')
            localized_owners.add(owner)
    require(dropdown_count == 5 and len(localized_owners) == 4, 'Expected one map selector and one reusable tactics editor')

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

    verify_map_card(data[PREFABS[0]], coop)
    verify_seat_actions(room, coop)
    verify_room_geometry(data[PREFABS[0]], data[PREFABS[2]], data[PREFABS[4]], coop)
    verify_art(data)
    print(f'PASS: {len(PREFABS)} prefabs, {references} internal references, required field/dropdown wiring')
    print(f'PASS: {len(new_keys)} complete five-locale entries (installed through the Localization API)')
    print('NOTE: this is static validation, not engine compilation or a two-client network test')


if __name__ == '__main__':
    try:
        main()
    except (OSError, ValueError) as error:
        print('FAIL: ' + str(error), file=sys.stderr)
        sys.exit(1)
