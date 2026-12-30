import subprocess, pathlib, sys
root = pathlib.Path(__file__).resolve().parent
csc = r'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
src = root / 'helper' / 'TarkovQuestOpsHelper.cs'
out = root / '塔科夫工具.exe'
args = [
    csc, '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001',
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:System.Web.Extensions.dll',
    r'/r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.dll',
    r'/r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.InteropServices.WindowsRuntime.dll',
    r'/r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.WindowsRuntime.dll',
    r'/r:C:\Windows\System32\WinMetadata\Windows.Foundation.winmd',
    r'/r:C:\Windows\System32\WinMetadata\Windows.Globalization.winmd',
    r'/r:C:\Windows\System32\WinMetadata\Windows.Media.winmd',
    r'/r:C:\Windows\System32\WinMetadata\Windows.Graphics.winmd',
    r'/r:C:\Windows\System32\WinMetadata\Windows.Storage.winmd',
    '/resource:' + str(root / '塔科夫任务行动板.html') + ',TarkovQuestOpsPage.html',
    '/resource:' + str(root / 'helper' / 'price_item_names.tsv') + ',TarkovQuestOpsItemNames.tsv',
    '/resource:' + str(root / 'helper' / 'stash_items.bin') + ',TarkovQuestOpsStashIcons.bin',
    '/resource:' + str(root / 'helper' / 'stash_short_names.tsv') + ',TarkovQuestOpsStashShortNames.tsv',
    '/win32icon:' + str(root / 'assets' / 'tarkov-tool.ico'),
    '/out:' + str(out), str(src), str(root / 'helper' / 'ScreenOcr.cs'), str(root / 'helper' / 'MerchantLoyalty.cs'), str(root / 'helper' / 'TaskListDetector.cs'),
    str(root / 'helper' / 'GameDisplay.cs'),
    str(root / 'helper' / 'TaskCatalog.cs'),
    '/resource:' + str(root / 'helper' / 'wiki-tasks.json') + ',WikiTasks.json',
    str(root / 'helper' / 'ItemTooltipDetector.cs'), str(root / 'helper' / 'ItemPriceService.cs'), str(root / 'helper' / 'UpdateService.cs'), str(root / 'helper' / 'PriceOverlay.cs'),
    str(root / 'helper' / 'ScreenshotDirectorySetup.cs'), str(root / 'helper' / 'StashScanner.cs'), str(root / 'helper' / 'StashPriceOverlay.cs'), str(root / 'helper' / 'StashLabelDetector.cs')
]
r = subprocess.run(args, capture_output=True, text=True, encoding='utf-8', errors='replace', timeout=120)
log = f'exit={r.returncode}\nSTDOUT:\n{r.stdout}\nSTDERR:\n{r.stderr}\n'
(root / 'build_helper.log').write_text(log, encoding='utf-8')
print(log)
