#!/usr/bin/python3
"""Offline HLSL -> SPIR-V -> GLSL ES 300 smoke test using the pinned local tools."""

import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile


SPECS = {
    'spirv-cross': {
        'version': 'vulkan-sdk-1.4.313.0',
        'source_url': 'https://codeload.github.com/KhronosGroup/SPIRV-Cross/tar.gz/refs/tags/vulkan-sdk-1.4.313.0',
        'source_dir': 'src/SPIRV-Cross',
        'build_dir': 'build/cross-build',
        'target': 'spirv-cross',
        'product': 'spirv-cross',
        'options': ['-DSPIRV_CROSS_ENABLE_TESTS=OFF', '-DSPIRV_CROSS_ENABLE_C_API=OFF'],
    },
    'glslang': {
        'version': '15.3.0',
        'source_url': 'https://codeload.github.com/KhronosGroup/glslang/tar.gz/refs/tags/15.3.0',
        'source_dir': 'src/glslang',
        'build_dir': 'build/glslang-build',
        'target': 'glslang-standalone',
        'product': 'StandAlone/glslang',
        'options': ['-DENABLE_OPT=OFF', '-DENABLE_HLSL=ON'],
    },
}
TERRAIN_SHADERS = ('BattleTerrainGround', 'BattleGroundBlend', 'BattleMeadow', 'BattleLake',
                   'BattleLandscapeProps', 'BattleExplorationFog')
URP_CORE = '#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"'


def run(args, **kwargs):
    args = [os.fspath(arg) for arg in args]
    result = subprocess.run(args, **kwargs)
    if result.returncode < 0:
        raise RuntimeError(f'{args[0]} was terminated by signal {-result.returncode}; '
                           'check macOS/Starpoint approval. No fallback executable was launched.')
    result.check_returncode()
    return result


def sha256(path):
    digest = hashlib.sha256()
    with path.open('rb') as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b''):
            digest.update(block)
    return digest.hexdigest()


def binary_path(tc, name):
    return tc / 'bin' / name


def ready_text(hashes):
    return ''.join(f'{hashes[name]}  bin/{name}\n' for name in SPECS)


def is_temporary(path):
    return path.is_relative_to('/tmp') or path.is_relative_to('/private/tmp')


def fixed_path(path):
    if path.resolve() != path or is_temporary(path):
        raise RuntimeError(f'Expected a real, non-temporary path: {path}')
    return path


def require_execution_approval(confirmed):
    if sys.platform == 'darwin' and not confirmed:
        raise RuntimeError('Execution not attempted on macOS. SHA-256 verifies integrity, not Starpoint approval. '
                           'Use --check-toolchain for a read-only check. Only use --run-approved after the '
                           'requested operation has been allowed through your normal security approval process.')


def ensure_toolchain(tc, cmake=None, *, execution_approved=False):
    """Never rebuild, download, sign, or bless a changed binary on a validation run."""
    fixed_path(tc)
    fixed_path(tc / 'bin')
    ready = fixed_path(tc / '.ready')
    version = fixed_path(tc / 'VERSION')
    metadata = json.loads(version.read_text(encoding='utf-8')) if version.is_file() else {}
    pins = {name: metadata.get('tools', {}).get(name, {}).get('sha256') for name in SPECS}
    if ready.is_file() and (not all(pins.values()) or ready.read_text(encoding='ascii') != ready_text(pins)):
        raise RuntimeError(f'{ready} disagrees with VERSION; inspect the local installation.')

    missing = []
    for name in SPECS:
        binary = fixed_path(binary_path(tc, name))
        if not binary.exists():
            missing.append(name)
            continue
        if not binary.is_file() or not os.access(binary, os.X_OK):
            raise RuntimeError(f'{binary} is not a regular executable file.')
        if not pins[name] or sha256(binary) != pins[name]:
            raise RuntimeError(f'SHA-256 mismatch or missing pin for {binary}; executable not launched.')

    if not missing and ready.is_file():
        return
    if cmake is None:
        missing_items = ', '.join(missing + ([] if ready.is_file() else ['.ready']))
        raise RuntimeError(f'Missing {missing_items} under {tc}; see VERSION and run --repair CMAKE_PATH.')
    repair_toolchain(tc, missing, metadata, cmake, execution_approved=execution_approved)
    ensure_toolchain(tc)


def repair_toolchain(tc, missing, metadata, cmake, *, execution_approved=False):
    """Explicit offline repair; keep valid binaries and archive CMake caches from old paths."""
    if missing:
        require_execution_approval(execution_approved)
        if not cmake.is_absolute():
            raise RuntimeError('Supply an absolute path to an installed CMake.')
        cmake = cmake.resolve(strict=True)
        if is_temporary(cmake) or not cmake.is_file() or not os.access(cmake, os.X_OK):
            raise RuntimeError('CMake must be an installed executable outside /tmp and /private/tmp.')
    build_root = fixed_path(tc / 'build')
    build_root.mkdir(parents=True, exist_ok=True)
    for name in missing:
        source = fixed_path(tc / SPECS[name]['source_dir'])
        if not (source / 'CMakeLists.txt').is_file():
            raise RuntimeError(f'Missing pinned sources: {source}. See CLAUDE.md / VERSION; no download attempted.')

    with tempfile.TemporaryDirectory(prefix='.repair-', dir=build_root) as work:
        work = Path(work)
        env = {**os.environ, 'TMPDIR': str(work)}
        staged = {}
        for name in missing:
            spec = SPECS[name]
            source = tc / spec['source_dir']
            build = fixed_path(tc / spec['build_dir'])
            cache = build / 'CMakeCache.txt'
            if build.exists():
                cache_lines = cache.read_text(errors='replace').splitlines() if cache.is_file() else []
                if (f'CMAKE_HOME_DIRECTORY:INTERNAL={source}' not in cache_lines
                        or f'CMAKE_CACHEFILE_DIR:INTERNAL={build}' not in cache_lines):
                    stamp = datetime.now(timezone.utc).strftime('%Y%m%dT%H%M%S%fZ')
                    build.rename(build.with_name(f'{build.name}.previous-{stamp}'))
            run([cmake, '-S', source, '-B', build, '-DCMAKE_BUILD_TYPE=Release', *spec['options']], env=env, cwd=work)
            run([cmake, '--build', build, '--config', 'Release', '--target', spec['target'], '--parallel'], env=env, cwd=work)
            product = fixed_path(build / spec['product'])
            staged[name] = work / name
            run(['/usr/bin/install', '-m', '0755', product, staged[name]])

        tools = metadata.setdefault('tools', {})
        for name, product in staged.items():
            tools[name] = dict(SPECS[name], binary=f'bin/{name}', sha256=sha256(product),
                               built_at=datetime.now(timezone.utc).isoformat(timespec='seconds'))
        metadata['repair'] = 'tools/validate-shaders.py --repair /absolute/path/to/cmake'
        (work / 'VERSION').write_text(json.dumps(metadata, indent=2) + '\n', encoding='utf-8')
        (work / '.ready').write_text(ready_text({name: tools[name]['sha256'] for name in SPECS}), encoding='ascii')
        (tc / 'bin').mkdir(exist_ok=True)
        for name, product in staged.items():
            product.rename(binary_path(tc, name))
        (work / 'VERSION').replace(tc / 'VERSION')
        (work / '.ready').replace(tc / '.ready')


def prepare_shader(path, scratch):
    blocks = re.findall(r'^\s*HLSLPROGRAM[ \t]*\n(.*?)^\s*ENDHLSL[ \t]*$',
                        path.read_text(encoding='utf-8-sig'), re.MULTILINE | re.DOTALL)
    if len(blocks) != 1:
        raise RuntimeError(f'{path}: the offline terrain check expects one HLSLPROGRAM block.')
    source = blocks[0]
    entries = dict(re.findall(r'^\s*#pragma\s+(vertex|fragment)\s+(\w+)', source, re.MULTILINE))
    if URP_CORE not in source or len(entries) != 2:
        raise RuntimeError(f'{path}: missing URP Core include or stage entry point.')
    hlsl = scratch / (path.stem + '.hlsl')
    hlsl.write_text(source.replace(URP_CORE, '#include "shader-validation-core.hlsl"'), encoding='utf-8')
    return hlsl, (entries['vertex'], entries['fragment'])


def validate(root, tc, prepared_hlsl, entries, *, execution_approved=False):
    require_execution_approval(execution_approved)
    glslang = binary_path(tc, 'glslang')
    spirv_cross = binary_path(tc, 'spirv-cross')
    shader_dir = root / 'Assets' / 'Shaders'
    with tempfile.TemporaryDirectory(prefix='gic-shader-data-') as scratch:
        scratch = Path(scratch)
        shaders = [(Path(prepared_hlsl).resolve(strict=True), entries)] if prepared_hlsl else [
            prepare_shader(shader_dir / f'{name}.shader', scratch) for name in TERRAIN_SHADERS]
        for shader, entry_points in shaders:
            stages = []
            for stage, entry, interface in zip(('vert', 'frag'), entry_points, ('out', 'in')):
                spv = scratch / f'{shader.stem}.{stage}.spv'
                glsl = scratch / f'{shader.stem}.{stage}'
                run([glslang, '-D', '-V', '--auto-map-bindings', '--auto-map-locations', '-e', entry, '-S', stage,
                     f'-I{shader.parent}', f'-I{shader_dir}', f'-I{root / "tools"}', '-o', spv, shader])
                names = [arg for i in range(16) for arg in ('--rename-interface-variable', interface, str(i), f'gic_varying_{i}')]
                run([spirv_cross, spv, '--es', '--version', '300', *names, '--output', glsl])
                if not glsl.read_text(encoding='utf-8').startswith('#version 300 es\n'):
                    raise RuntimeError(f'{glsl}: not GLSL ES 300')
                stages.append(glsl)
            run([glslang, '-l', *stages])
            print(f'PASS: {shader.stem} vertex/fragment compiled and linked as GLSL ES 300.', flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument('--check-toolchain', action='store_true', help='verify hashes without launching either binary')
    mode.add_argument('--repair', type=Path, metavar='CMAKE_PATH', help='rebuild only missing tools from the local sources')
    mode.add_argument('--hlsl', type=Path, metavar='FILE', help='validate a prepared HLSL file instead of the terrain shaders')
    parser.add_argument('--entries', nargs=2, metavar=('VERTEX', 'FRAGMENT'), default=('Vert', 'Frag'))
    parser.add_argument('--run-approved', action='store_true',
                        help='confirm execution is already authorized on macOS; does not grant approval')
    args = parser.parse_args()
    root = Path(run(['/usr/bin/git', '-C', Path(__file__).resolve().parent, 'rev-parse', '--show-toplevel'],
                    capture_output=True, text=True).stdout.strip()).resolve()
    tc = root / 'tools' / '.toolchain'
    ensure_toolchain(tc, args.repair, execution_approved=args.run_approved)
    print('PASS: local toolchain SHA-256 matches .ready and VERSION.', flush=True)
    if not args.check_toolchain and args.repair is None:
        validate(root, tc, args.hlsl, args.entries, execution_approved=args.run_approved)


if __name__ == '__main__':
    try:
        main()
    except (OSError, ValueError, RuntimeError, subprocess.CalledProcessError) as error:
        print(f'FAIL: {error}', file=sys.stderr)
        sys.exit(1)
