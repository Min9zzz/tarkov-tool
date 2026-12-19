import hashlib
import pathlib
import shutil

root = pathlib.Path(__file__).resolve().parent
src = root / '塔科夫工具.exe'
if not src.exists():
    raise SystemExit('missing ' + str(src))

# Single-file release: the exe embeds the page and all runtime resources.
rel = root / '塔科夫工具_单文件版'
rel.mkdir(exist_ok=True)
# Keep the exe-adjacent runtime data (settings/logs generated on first run);
# replace only the packaged executable and any unexpected top-level files.
for entry in rel.iterdir():
    if entry.name == 'TarkovQuestOpsData':
        continue
    if entry.is_dir():
        shutil.rmtree(entry)
    else:
        entry.unlink()
dst = rel / '塔科夫工具.exe'
shutil.copy2(src, dst)

# Remove superseded delivery folders/archives so there is exactly one
# distributable executable to hand to the user.
legacy_zip = root / '塔科夫任务行动板_悬浮窗版.zip'
if legacy_zip.exists():
    legacy_zip.unlink()
legacy_dir = root / '塔科夫任务行动板_悬浮窗版'
if legacy_dir.exists():
    shutil.rmtree(legacy_dir)
legacy_exe = root / '塔科夫悬浮窗助手.exe'
if legacy_exe.exists():
    legacy_exe.unlink()

files = sorted(p for p in rel.iterdir() if p.is_file())
if len(files) != 1 or files[0].name != '塔科夫工具.exe':
    raise SystemExit('single-file release check failed: ' + repr([p.name for p in files]))

data = dst.read_bytes()
line = f'{dst.name}	{len(data)} bytes	sha256 {hashlib.sha256(data).hexdigest()}'
(root / 'package_release.log').write_text(line, encoding='utf-8')
print(line)
print('single file:', dst)
