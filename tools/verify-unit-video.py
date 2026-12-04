#!/usr/bin/env python3
"""Exercise the production video switching code without a native video decoder (.NET 8 SDK)."""
import argparse
from pathlib import Path
import subprocess
from xml.sax.saxutils import escape

ROOT = Path(__file__).resolve().parent.parent


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--dotnet', default='dotnet')
    parser.add_argument('--work-dir', type=Path, default=ROOT / 'Temp/unit-video-check')
    parser.add_argument('--engine-managed', type=Path, help='also type-check against UnityEngine managed DLLs')
    args = parser.parse_args()
    work = args.work_dir.resolve()
    work.mkdir(parents=True, exist_ok=True)
    (work / 'NuGet.Config').write_text('<configuration><packageSources><clear /></packageSources></configuration>\n')
    project = work / 'VideoCheck.csproj'
    source = escape(str(ROOT / 'tools/tests/unit-video/Program.cs'))
    project.write_text(f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="{source}" />
    <Reference Include="Microsoft.CodeAnalysis" HintPath="$(MSBuildSDKsPath)/../Roslyn/bincore/Microsoft.CodeAnalysis.dll" />
    <Reference Include="Microsoft.CodeAnalysis.CSharp" HintPath="$(MSBuildSDKsPath)/../Roslyn/bincore/Microsoft.CodeAnalysis.CSharp.dll" />
  </ItemGroup>
</Project>\n''')
    command = [args.dotnet, 'run', '--project', str(project), '--', str(ROOT)]
    if args.engine_managed:
        command.append(str(args.engine_managed.resolve()))
    return subprocess.run(command, cwd=work, check=False).returncode


if __name__ == '__main__':
    raise SystemExit(main())
