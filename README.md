# 塔科夫工具（Tarkov Tool）

逃离塔科夫的本地任务行动板与桌面悬浮窗助手：任务清单、下图准备、全地图定位、游戏内截图键悬停价格查询、图文使用教程，以及自动更新。

> 本项目与 Battlestate Games、BattlEye、Tarkov.dev、逃离塔科夫中文 Wiki 无隶属关系。游戏名称、图标与相关素材归其权利人所有。请自行评估第三方工具的使用风险。

## 下载

- 最新版（单文件 exe）：[Releases](https://github.com/Min9zzz/tarkov-tool/releases/latest)
- 使用说明：[使用说明.md](使用说明.md)
- 当前版本：`1.6.3`

程序是单个自包含 exe，页面、任务数据、图标和价格物品表都内嵌在 exe 内。运行时需要系统安装 Microsoft Edge（找不到时尝试 Chrome）以及 Windows 10/11 自带的 OCR。

## 功能

- **任务清单 / 下图准备**：按地图筛选和追踪任务，查看前置、材料、钥匙和奖励。
- **游戏日志自动同步**：自动识别当前 PVP / PVE 模式，并从 `push-notifications` 日志同步已完成、已接取 / 进行中、已失败任务；游戏写入新日志后会在几秒内自动更新当前模式。已完成与已接取在切换时会互相清理同任务的旧状态。
- **全地图**：离线地图底图，支持标注类型多选、逐标签勾选、图层与标记详情。**任务相关 → 当前任务筛选**只过滤“任务相关”类标注，保留当前 PVP/PVE 档案里已接取且未完成、未失败的任务；其他标注类型仍按各自勾选状态显示。定位模式重新截图定位时会保留当前类别勾选与当前任务筛选，不会重置为全部标注。
- **游戏内截图键定位**：使用游戏内设置的截图按键保存截图，识别带坐标的游戏截图，自动切地图、楼层并显示人物位置；进入战局自动进入定位模式。
- **定位模式**：精简界面、任务列表自动收起、无边框小窗。窗口位置、大小和最大化状态会按模式分别记住。地图左侧有上、下箭头和当前楼层标签，可手动切到其他楼层；到最高层 / 最低层时对应箭头自动变暗禁用。
- **游戏内截图键悬停物品价格**：识别详情提示和背包格内深色悬停名称，通过 tarkov.dev JSON API 查询跳蚤市场价与最高商人收购价。PVP / PVE 价格数据启动时后台预热并写入本地缓存；缓存过期先用旧数据、后台刷新，不阻塞查询。查询失败时浮窗会显示原因；结果返回后自动关闭，默认 1 秒，可在“设置与进度 → 价格浮窗显示时间”调整为 0.5–10 秒。价格浮窗不响应 Esc，不安装全局键盘钩子、不轮询键盘，也不注册 Raw Input。
- **路径设置与启动检查**：游戏截图目录和游戏日志目录各有“自动识别路径 / 更改路径”按钮，显示路径是否有效。启动时自动检查两项目录，任一缺失、不可读或不含所需日志时会弹出“启动路径检查”；修正并验证通过后自动关闭，仍无效则继续提示并在顶部保留警告条。截图只用于战局定位、价格查询和截图目录清理；日志用于自动同步任务状态。
- **定时自动清理截图**：在“清空截图”旁可开启定时清理，周期支持每 1 小时、每 6 小时、每 1 天或每 3 天；默认关闭，也可随时关闭。
- **透明度**：定位模式下左下角有带“透明度”文字的箭头按钮，点开滑条调整窗口透明度，不影响常规模式。
- **鼠标锁定**：`Ctrl+Alt+L` 切换置顶穿透。
- **设置与进度**：档案输入已全部移除；包含快捷键、游戏截图目录、游戏日志目录、版本更新和进度备份。所有等级／声望／商人门槛只作为任务资料，需在游戏内确认。
- **图文使用教程**：顶部“教程”按钮（设置旁）打开 6 节图文手册，涵盖快速上手、任务清单、下图准备、全地图与定位、日志自动同步、路径／更新与备份；配图已内嵌，离线可看。
- **自动更新**：启动时检查 GitHub Releases；有新版本时弹出提示，可选择 **GitHub 直接更新**、**镜像更新（无需科学上网）** 或 **暂不更新**。暂不更新只跳过本次运行，下次启动会再次提醒同一版本。

## 国内网络与镜像下载

自动检查更新时会同时尝试 GitHub 官方 API 与多个国内可达的镜像入口，并自动使用响应较快的入口。更新弹窗提供两种明确的下载方式：

- **GitHub 直接更新**：只走 GitHub 官方 API / Release 下载，适合可以直连 GitHub 的网络。
- **镜像更新（无需科学上网）**：只走 jsDelivr 的 Gcore / CDN 节点和 gh-proxy 系列镜像，适合无法访问 GitHub 的网络。

- GitHub 官方 API / Release
- [gh-proxy](https://gh-proxy.com/) 的 API 与文件镜像（`gh-proxy.com`、`edgeone.gh-proxy.org`、`cdn.gh-proxy.org`）
- [jsDelivr](https://www.jsdelivr.com/) 的 Gcore / CDN 节点（同一版本 exe 以 `dist/v1.6.3/TarkovTool.bin` 名义提交到仓库，内容就是 exe；jsDelivr 不提供 `.exe` 扩展名）

选定方式后会先在所选通道内自动测速；每条线路下载的更新包都必须通过 GitHub Release 提供的 SHA-256 校验。当前线路失败时会自动切换所选通道内的下一条；如果该通道全部失败，会保留旧版本并提示，此时可以重新选择另一种更新方式。

最新版的免代理手动下载地址：

- [jsDelivr Gcore 镜像](https://gcore.jsdelivr.net/gh/Min9zzz/tarkov-tool@v1.6.3/dist/v1.6.3/TarkovTool.bin)
- [jsDelivr CDN 镜像](https://cdn.jsdelivr.net/gh/Min9zzz/tarkov-tool@v1.6.3/dist/v1.6.3/TarkovTool.bin)
- [gh-proxy 镜像](https://gh-proxy.com/https://github.com/Min9zzz/tarkov-tool/releases/download/v1.6.3/TarkovTool.exe)

jsDelivr 两个链接下载到的文件名是 `TarkovTool.bin`，下载后改名为 `塔科夫工具.exe` 即可；自动更新器会直接用这些字节，并在安装前校验 SHA-256。

注意：`v1.2.1` 及更早版本的更新器还没有镜像线路，如果无法访问 GitHub，请手动下载一次 `v1.6.3`；从 `v1.3.0` 开始后续自动更新无需科学上网。

## 自动更新

- 启动后会向 [最新 Release](https://github.com/Min9zzz/tarkov-tool/releases/latest) 检查版本。
- 有新版本时，页面会显示更新说明、当前版本与最新版本。
- **GitHub 直接更新 / 镜像更新（无需科学上网）**：按所选通道下载 `塔科夫工具.exe`，校验 SHA-256，校验通过后自动替换并重启。更新失败会恢复旧版本，并可改选另一条通道。
- **暂不更新**：仅本次运行不再提醒，不会记住忽略版本；下次启动会自动再次提示。也可在“设置与进度 → 版本更新 → 检查更新”里手动检查。
- 发布新版本时，在 GitHub Releases 上传一个 exe 资产（GitHub 当前不接受中文资产名，因此当前 Release 使用 `TarkovTool.exe`）和 `SHA256SUMS.txt`；GitHub 会自动为资产提供 `sha256:` 摘要。更新器只接受带 SHA-256 校验值的 exe 资产。

## 本地构建（Windows）

需要：

- Windows 10/11
- .NET Framework 4.x（`csc.exe`）
- Python 3（仅用于打包脚本）
- Microsoft Edge 或 Chrome（运行时）

构建步骤：

```powershell
python node_check_app.py
python bundle.py
python build_helper.py
python package_release.py
```

- `bundle.py` 生成内嵌页面 `塔科夫任务行动板.html`。
- `build_helper.py` 编译 `塔科夫工具.exe`（带有图标和页面资源）。
- `package_release.py` 生成单文件交付目录 `塔科夫工具_单文件版/塔科夫工具.exe`。

## 目录

| 路径 | 说明 |
| --- | --- |
| `app/` | 页面、任务数据、地图数据、样式与交互脚本 |
| `helper/` | C# WinForms 助手：HTTP 服务、截图/OCR、价格浮窗、窗口管理、自动更新 |
| `assets/` | 图标、favicon 与内嵌教程配图 |
| `build_helper.py` | 编译助手 exe |
| `bundle.py` | 将页面合并为单个 HTML 资源 |
| `package_release.py` | 生成单文件发布目录 |
| `使用说明.md` | 面向用户的功能说明 |

## 数据来源

- 地图底图、地图标注、任务文本：逃离塔科夫中文 Wiki（`eftarkov.com`）
- 任务依赖、等级 / 商人门槛：Tarkov.dev 社区数据库
- 实时价格：Tarkov.dev JSON API（`json.tarkov.dev`）

## 隐私

- 所有进度、设置、地图筛选保存在本机浏览器 / 配置文件。
- 不读取游戏内存、不注入游戏进程、不向游戏发送输入、不修改游戏文件。
- 自动更新只请求 GitHub API、Release 资产与 tarkov.dev 价格接口。
