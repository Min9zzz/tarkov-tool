"""Package a built portable executable as a per-user installation ZIP."""
import argparse
import os
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory
from zipfile import ZipFile, ZIP_DEFLATED

root = Path(__file__).resolve().parent
parser = argparse.ArgumentParser()
parser.add_argument("app", nargs="?", type=Path, default=root / "塔科夫工具.exe")
args = parser.parse_args()
app = args.app.resolve(strict=True)
compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
with TemporaryDirectory() as folder:
    exe = Path(folder) / "TarkovToolSetup.exe"
    subprocess.run([str(compiler), "/nologo", "/target:winexe", "/platform:x64",
                    "/optimize+", "/codepage:65001", "/r:Microsoft.CSharp.dll",
                    f"/resource:{app},TarkovTool.exe", f"/out:{exe}",
                    f"/win32icon:{root / 'assets/tarkov-tool.ico'}",
                    str(root / "helper/UserSetup.cs")], check=True)
    with ZipFile(app.parent / "TarkovTool-Setup.zip", "w", ZIP_DEFLATED) as archive:
        archive.write(exe, exe.name)
