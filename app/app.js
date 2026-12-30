(() => {
  'use strict';

  const DATA = window.EFT_DATA;
  if (!DATA) {
    document.getElementById('app').innerHTML = '<div style="padding:40px;color:#e8e4d9;font-family:sans-serif">数据文件没有加载成功。请确认 data.js 与 index.html 在同一个文件夹中。</div>';
    return;
  }

  const MODES = ['pvp', 'pve'];
  const MODE_LABELS = { pvp: 'PVP', pve: 'PVE' };
  const STORAGE_KEY = 'tarkov-quest-ops-v1';
  const MAP_LABEL_STORAGE_KEY = 'tarkov-quest-ops-map-labels-v1';
  const RAID_AUTO_FOCUS_STORAGE_KEY = 'tarkov-quest-ops-raid-auto-focus-v1';
  const FOCUS_LIST_AUTO_COLLAPSE_MS = 3000;
  const MAP_BY_KEY = Object.fromEntries(DATA.maps.map(m => [m.k, m]));
  const MAP_NAME_BY_KEY = Object.fromEntries(DATA.maps.map(m => [m.k, m.n]));
  MAP_NAME_BY_KEY['dead-end'] = '末路';
  const story = window.EFT_STORY || { chapters: [], points: {} };
  if (story.chapters.length) DATA.traders.unshift({id:'story', n:'主线任务'});
  for (const mode of MODES) {
    for (const chapter of story.chapters) {
      if (!DATA.tasks[mode][chapter.id]) DATA.order[mode].push(chapter.id);
      DATA.tasks[mode][chapter.id] = chapter;
    }
  }
  const TRADER_BY_ID = Object.fromEntries(DATA.traders.map(t => [t.id, t]));
  const TRADER_INDEX = Object.fromEntries(DATA.traders.map((t, i) => [t.id, i]));
  const TRADER_IMG = id => window.__TRADER_IMAGES__?.[id] || 'https://assets.tarkov.dev/' + id + '.webp';
  const ITEMS = { ...story.items, ...DATA.items };
  const EFT_MAPS = (window.EFT_MAPS && Array.isArray(window.EFT_MAPS.maps)) ? window.EFT_MAPS : { maps: [], assets: {}, icons: {}, thumbs: {}, sourceName: '逃离塔科夫中文Wiki', sourceBase: 'https://www.eftarkov.com', sourceIndex: 'https://www.eftarkov.com/map', generatedAt: '' };
  const WIKI_MAP_BY_ID = Object.fromEntries(EFT_MAPS.maps.map(m => [m.id, m]));
  const mapSvgTextCache = new Map();
  const HOTKEY_BINDINGS = {
    lock: { label: '鼠标锁定 / 解锁', description: '专注模式始终置顶。常规和定位模式锁定后置顶。锁定时鼠标穿透窗口。', textKey: 'hotkey', modsKey: 'hotkeyModifiers', keyKey: 'hotkeyKey', okKey: 'hotkeyOk', defaultMods: 3, defaultVk: 76, defaultText: 'Ctrl+Alt+L' },
    mapOnly: { label: '定位模式：切换专注模式', description: '在定位模式中按一次，只显示圆形地图和地图标记，圆外透明。再按一次恢复定位界面。', textKey: 'mapOnlyHotkey', modsKey: 'mapOnlyHotkeyModifiers', keyKey: 'mapOnlyHotkeyKey', okKey: 'mapOnlyHotkeyOk', defaultMods: 3, defaultVk: 77, defaultText: 'Ctrl+Alt+M' },
    stashPrice: { label: '关闭仓库标价', description: '隐藏当前所有仓库价格标签。再次使用游戏截图键可重新标价。', textKey: 'stashPriceHotkey', modsKey: 'stashPriceHotkeyModifiers', keyKey: 'stashPriceHotkeyKey', okKey: 'stashPriceHotkeyOk', defaultMods: 3, defaultVk: 80, defaultText: 'Ctrl+Alt+P' }
  };
  const HOTKEY_KEY_CHOICES = (() => {
    const choices = [];
    for (let i = 0; i < 26; i++) choices.push({ vk: 65 + i, label: String.fromCharCode(65 + i) });
    for (let i = 0; i < 10; i++) choices.push({ vk: 48 + i, label: String(i) });
    for (let i = 1; i <= 12; i++) choices.push({ vk: 111 + i, label: 'F' + i });
    [[32, 'Space'], [9, 'Tab'], [13, 'Enter'], [45, 'Insert'], [46, 'Delete'], [36, 'Home'], [35, 'End'], [33, 'PageUp'], [34, 'PageDown'], [37, 'Left'], [38, 'Up'], [39, 'Right'], [40, 'Down']]
      .forEach(item => choices.push({ vk: item[0], label: item[1] }));
    return choices;
  })();

  const TUTORIAL_TOPICS = [
    {
      id: 'overview', nav: '快速上手', icon: 'target',
      title: '第一次使用，先找到这四个入口',
      intro: '这个工具围绕一趟行动展开：先选对模式和地图，任务状态由本地日志自动同步。',
      gallery: [
        { image: 'overview', alt: '顶部模式、地图栏、功能目录和设置入口', caption: '① 选择模式　② 选择地图　③ 切换功能　④ 打开设置' },
        { image: 'server', alt: '常规界面导航栏右侧的服务器状态和红色离线提示', caption: '维护示例 · 鼠标停在服务器状态上可查看原因和最近查询时间。', after: 1 },
        { image: 'recovery', alt: '设置顶部的服务器维护结束提醒开关', caption: '设置 → 服务器维护结束提醒。绿色为开启，点击一次即可关闭并保存。', after: 2 },
        { image: 'notice', alt: '服务器已恢复在线的桌面弹窗', caption: '恢复在线时的提醒示例。点弹窗可提前关闭。', after: 3 }
      ],
      steps: [
        { title: '选择模式', text: '右上角“PVP / PVE”切换模式。两边的任务进度分开保存，先确认没有选错。' },
        { title: '查看服务器状态', text: '启动后自动查询 BSG 官方状态，每分钟刷新。绿色“在线”表示官方总体正常，红色“离线”表示更新维护或停机，黄色“部分异常”表示部分服务有问题。灰色“未知”表示暂时查不到，30 秒后自动重试。此提示只在常规界面显示。' },
        { title: '等待维护结束', text: '提醒默认开启。工具运行期间，官方状态从离线恢复在线时，主屏幕右下角会弹窗 12 秒，并播放一次系统提示音。最小化、定位和专注模式下也有效。启动时已经在线不会提醒。请保持桌面助手运行，声音受系统静音和声音方案影响。' },
        { title: '开启日志自动同步', text: '页面底部“日志同步：开”会自动读取游戏日志，把已完成、已接取 / 进行中和已失败任务写入当前 PVP / PVE 任务进度。开始截图和停止截图仅用于主线。' },
        { title: '挑地图、看任务', text: '在上方地图栏选这趟要下的地图，或在“全地图”里比较。下图准备只列已接取任务。查找其他任务时，点任务搜索并输入关键词。' },
        { title: '需要时用游戏截图定位', text: '在游戏内用系统截图按键保存带坐标的截图，页面会自动识别地图并显示人物位置与朝向。截图也可以查价。任务进度通过游戏日志同步。' }
      ],
      tip: '所有进度只保存在本机浏览器里。换电脑前，在“设置与进度”底部导出进度备份。'
    },
    {
      id: 'tasks', nav: '任务搜索', icon: 'list',
      title: '搜索任务并查看详情',
      intro: '直接点商人头像查看该商人的任务，或输入任务名、目标、钥匙或物品搜索。打开详情不会改变任务进度。未接取、暂不想做和已结束的任务也能找到。',
      gallery: [
        { image: 'filters', alt: '商人头像和名字、关键词输入框与任务搜索结果', caption: '① 点击商人　② 可输入关键词缩小范围　③ 点任务名查看详情' },
        { image: 'quickdone', alt: '任务搜索中的已完成复选框', caption: '完成状态会保存在当前模式下。误点可点撤销。', after: 2 },
        { image: 'story', alt: '独立的主线任务页和统一的截图按钮', caption: '主线任务 · 开始后可连截多个章节，点击停止截图自动保存。', after: 4 },
        { image: 'tasks', alt: '任务详情中的名称、状态按钮与目标', caption: '① 任务名称　② 标记完成、接取或失败　③ 核对目标', after: 3 }
      ],
      steps: [
        { title: '按商人或关键词查找', text: '每次打开工具都会在后台检查中文 Wiki 的任务列表，离线时沿用本地数据。新任务收录后会重新匹配已有日志。点击头像或名字即可查看该商人的任务，选中后会高亮。再点一次取消选择，保留输入的关键词。未选择商人且搜索框为空时不列任务。可以输入中文或英文名称，也可以用空格组合多个关键词。默认跨地图查找，任务名称匹配的结果优先。' },
        { title: '勾选已完成', text: '在下图准备中勾选任务前的方框，或在搜索结果中勾选“已完成”。完成后该任务从下图准备移除，仍可通过搜索查看。' },
        { title: '暂不想做', text: '勾选后任务不再计入下图准备和地图统计。仍可在搜索结果或“暂不想做”中取消勾选。' },
        { title: '打开详情核对', text: '点任务卡打开右侧任务详情，查看任务目标、接取条件、钥匙与物品、任务奖励和潜在失败条件。需要在多个地点完成的任务会按地点划分目标，并单独标出“不限地点 / 多地可选”；下图准备里还会提示其他地点。这些只是目标分组，不代表各地点的完成进度。' },
        { title: '主线任务', text: '点击全地图右侧的主线任务，再点开始截图。用游戏截图键逐章截取含标题、状态和目标的完整页面，点击停止截图即可自动同步整批进度。期间暂停识价。整章完成时自动勾选主线步骤，分支保留原记录。取消整章完成可恢复逐项编辑。地图上主线指南针默认红底，设置里可修改主线任务标记颜色。' },
        { title: '自动同步与手动纠正', text: '游戏日志会自动标记已接取、已完成和已失败；旧日志缺失时，在详情中点“接取并追踪”即可手动补录。' },
        { title: '需要更多攻略', text: '详情底部可以打开完整 Wiki 攻略。游戏内任务日志和实际进度始终优先，任务数据会随版本更新而变化。' }
      ],
      tip: '“前置已满足 / 前置未齐”只根据前置任务判断；角色等级、阵营、商人等级与声望请在游戏内确认。'
    },
    {
      id: 'prep', nav: '下图准备', icon: 'backpack',
      title: '下图准备：这一趟带什么、做什么',
      intro: '下图准备只列已接取且进行中的任务。选择地图后，携行清单会按本图已接取的任务生成。',
      gallery: [
        {image: 'prep',alt:'下图准备页面的本图可推进任务、携行清单和复制清单按钮',caption:'① 专注列表　② 勾选已备物品　③ 专注此任务'},
        {image: 'storyPack',alt:'森林携行清单中主线修理目标需要的工具',caption:'主线示例 · 在森林修复通讯基站时需带一套工具。点击物品查看关联章节。',after:3}
      ],
      steps: [
        { title: '选择这趟的地图', text: '上方地图栏选择具体地图；如果选“全地图”，会看到各张地图的已接取任务总览。' },
        { title: '只看已接取的任务', text: '已经满足前置条件但没有接取的任务不会列出。想了解这些任务时，到任务搜索输入关键词查看详情。' },
        { title: '专注此任务', text: '在已接取的战局任务旁点击“专注此任务”，可同时选择多个。下图准备和定位侧栏的专注列表会列出本图的选择，全地图总览可查看全部。点击“不再专注此任务”恢复原图标。PVP 和 PVE 分开保存。' },
        { title: '核对携行清单', text: '清单只列本图需要自备的钥匙和带入物品。主线按已识别的当前目标准备，勾选完成后移除对应需求。相同物品的需求数量会累计。点击物品查看对应任务，备好后勾选。任务邮件发放的物品可在任务详情中查看，不算作需自带物品。' },
        { title: '复制清单', text: '点复制按钮，把任务与携行清单发到聊天或便签。切换地图或模式后，清单会按新的上下文重新计算。' }
      ],
      tip: '携行清单只依据已接取任务与任务数据计算，进图前请再结合游戏内仓库和实际任务要求核对。'
    },
    {
      id: 'maps', nav: '全地图与定位', icon: 'map',
      title: '全地图与战局定位',
      intro: '用交互地图查点位、任务标注和撤离点；进战局后，用游戏截图识别当前位置与朝向。',
      gallery: [
        { image: 'maps', alt: '全地图页面的地图与楼层选择、标注筛选和任务筛选', caption: '① 选择地图　② 切换楼层　③ 筛选标注　④ 手动进入定位模式' },
        { image: 'exits', alt: '塔科夫街区一层地图上的升降梯撤离点，图标上方有白色上三角，下方显示名称', caption: '在街区一层也能看到“升降梯”的名称。白色上三角表示撤离点在更高楼层。', after: 5 }
      ],
      steps: [
        { title: '选地图和楼层', text: '进入“全地图”，选择地图并切换楼层。可以拖动平移、滚轮或按钮放大；底图以矢量 SVG 内联渲染，高倍放大时建筑边界、文字和小图标仍保持清晰。点击带任务关联的标记会直接打开对应任务 Wiki；点击其他标注查看详情。' },
        { title: '过滤标注', text: '用搜索和“当前任务筛选”只看任务相关标注；类别勾选可以单独开关每一类标注。出生点可细分为 Scav、PMC、BOSS、邪教徒和其他敌人出生点；物品刷新点下可细分高级物资，如娃娃、情报、金蛋、气体分析仪及破冰船的高端电子仪器刷新点。当前任务筛选只过滤任务类标注，PVP/PVE 两种模式都可使用这些细分。当前 Wiki 地图数据没有私酒刷新点坐标。' },
        { title: '用截图定位', text: '在游戏里用系统设置的截图按键保存带坐标的原图，不需要在页面点“开始截图”。进入战局后保存新截图，助手会自动识别地图并显示人物位置。' },
        { title: '楼层与透明度', text: '定位模式地图左侧有上、下箭头和当前楼层标签，可以查看其他楼层；到顶或到底时对应箭头会变暗禁用。点击任务标记同样可以直接打开任务 Wiki。左下角带“透明度”文字的箭头可以调整窗口透明度。需要新的位置时，再按一次游戏内截图按键即可。' },
        { title: '任务、出生点和撤离点的跨层箭头', text: '任务标记、出生点和撤离点在所有楼层显示。白色上三角表示目标在上层，下三角表示目标在下层，同层不加三角。撤离点在所有楼层都显示名称。任务和出生点跨层时只显示图标和箭头，其他标注只在本层显示。' },
        { title: '手动进入定位模式', text: '点顶栏“定位模式”使用当前地图。进入战局时会自动切换一次。如果你手动切回常规界面，本局后续截图不会强制切回定位模式。圆形地图与拖动操作见下一节。' }
      ],
      tip: '文件名里的坐标不要改，否则无法定位。实时定位只读取本地截图，不读取游戏内存，也不会向游戏发送按键。定位模式左下角带“透明度”文字的箭头可调整窗口透明度；顶栏“定位模式”可手动进入，左侧“常规”可随时返回。'
    },
    {
      id: 'focus', nav: '定位与专注模式', icon: 'target',
      title: '从定位窗口切换到圆形地图',
      intro: '先在定位模式里选择楼层和标记。进入专注模式后，标题栏、侧栏和地图控件都会隐藏。',
      gallery: [
        { image: 'position', alt: '定位模式的侧栏、楼层按钮、标注筛选和左下角透明度', caption: '定位模式 · 左侧展开专注列表，重点任务的罗盘表盘默认显示蓝色，白色三角提示楼层。' },
        { image: 'autoRaid', alt: '战局自动专注与锁定开关', caption: '设置 · 开启后下次入局自动专注并锁定，出局解锁并返回常规界面。', after: 1 },
        { image: 'storyColor', alt: '主线任务和剧情相关标记的两个颜色选择器', caption: '主线目标默认红底，剧情解锁等其他剧情点默认黄底。可分别调色或恢复默认。', after: 1 },
        { image: 'priority', alt: '设置中的专注任务标记颜色和恢复蓝色按钮', caption: '设置 · 点击色块立即改色，点击恢复蓝色可重置。', after: 1 },
        { image: 'focus', alt: '专注模式的圆形地图和细边框', caption: '专注模式 · 图中的黑色外侧在桌面上透明。按住圆边向外拖动可放大。', after: 2 }
      ],
      steps: [
        { title: '专注列表', text: '左侧“任务列表”可添加重点任务，点击“专注列表”查看或移除。专注任务保留原图标，罗盘的白色表盘默认变为蓝色。可在设置中调整专注任务标记颜色。标记仍受地图筛选限制。' },
        { title: '战局自动专注与锁定', text: '在设置中开启后，下次进入战局会切换到圆形地图，恢复上次的大小和位置，并锁定鼠标。按 {lock} 解锁后可自行移动、缩放或切换模式。离局自动解锁并返回常规界面。常规、定位、专注分别记忆位置和大小。每次进出各执行一次，快捷键不可用时不会自动锁定。' },
        { title: '进入定位模式', text: '点顶栏“定位模式”，或等待进入战局后自动切换。手动进入只改变界面，在游戏里截图后才能看到自己的位置。' },
        { title: '切换专注模式', text: '在定位模式按 {mapOnly}。再按一次恢复定位窗口。按 Esc 直接回到常规界面。' },
        { title: '移动地图或窗口', text: '解锁后，按住{pan}拖动地图内容，按住{move}拖动圆内区域可移动整个窗口。普通定位模式也用这两个按键。' },
        { title: '改变圆形大小', text: '鼠标靠近圆边，光标变成双向箭头后按住{rim}拖动。松手后记住直径，定位窗口的尺寸不变。滚轮单独控制地图内容的缩放。' },
        { title: '防止误触', text: '位置调好后按 {lock}，鼠标会穿透窗口。需要再次拖动或缩放时，再按一次解锁。' }
      ],
      tip: '看不到想要的标记时，按 {mapOnly} 回到定位模式检查楼层、标注和任务筛选。'
    },
    {
      id: 'controls', nav: '鼠标与快捷键', icon: 'key',
      title: '把拖动操作和快捷键换成自己习惯的按键',
      intro: '从常规界面右上角进入“设置”。配图使用默认键位，下方步骤按当前配置显示。',
      gallery: [
        { image: 'mouse', alt: '地图鼠标操作中的三个鼠标键选择框和保存按钮', caption: '地图鼠标操作 · 默认中键平移、左键移动窗口、左键拖圆边。' },
        { image: 'conflict', alt: '平移地图和移动窗口都选左键，出现冲突提示', caption: '冲突示例 · 前两项不能同键，改其中一项后即可保存。', after: 1 },
        { image: 'keys', alt: '快捷键设置中鼠标锁定和专注模式的修饰键、主键和保存按钮', caption: '快捷键设置 · 每一项分别保存。关闭仓库价格标签的按键在“仓库标价”中。', after: 2 }
      ],
      steps: [
        { title: '修改拖动按键', text: '展开“地图鼠标操作”，为平移地图、移动窗口、调整专注模式圆边选择左键、中键或右键，点“保存鼠标设置”。圆边优先调整大小，允许和地图内部共用按键。' },
        { title: '处理右键拖动', text: '工具窗口内已关闭 Edge 右键画线手势。右键可以绑定到地图操作，日常浏览器的设置不变。' },
        { title: '修改键盘快捷键', text: '展开“快捷键设置”，勾选 Ctrl、Alt 或 Win 中至少一个，再选主键。F1 至 F12 可以单独使用。点对应的“保存快捷键”立即生效。' },
        { title: '检查占用', text: '锁定鼠标（{lock}）、切换专注（{mapOnly}）、关闭仓库标价（{stashPrice}）不能重复。按冲突提示换一组按键。如果提示未注册，检查其他程序是否占用该组合。' }
      ],
      tip: '要交换平移和移动窗口的按键，可在两个选择框里都改好后一次保存。'
    },
    {
      id: 'stash', nav: '仓库截图标价', icon: 'box',
      title: '一次截图查看仓库物品价格',
      intro: '在战局外打开仓库或容器，确认工具的 PVP / PVE 模式。工具会按物品比较商人最高收购价和跳蚤市场近期低价，显示较高的一项。',
      gallery: [
        { image: 'tags', alt: '蓝色商人价、红色跳蚤价、灰色无报价及带约等号的参考价', caption: '默认颜色与示例金额 · 标签显示单件价格，堆叠数量不乘算。' },
        { image: 'stash', alt: '仓库标价面板里的两种颜色预览和关闭标价快捷键', caption: '设置 → 仓库标价 · 消失方式、颜色和快捷键分别保存。', after: 2 }
      ],
      steps: [
        { title: '对准仓库截图', text: '把鼠标移到空白处，避免提示框挡住物品。按游戏内截图键，保持仓库画面不动，等待标签贴到识别出的物品上。多格物品在右下方的可见格显示价格。' },
        { title: '读懂标签', text: '标签右下角显示出价最高的商人名（如 Skier）或“跳蚤”。默认蓝底表示商人价更高，红底表示跳蚤价更高或两者相同。只有一方有报价时用该方颜色。灰底“无报价”表示识别到了物品但没有有效价格。≈ 表示枪械或预设参考价，不含自定义改装。' },
        { title: '修改底色', text: '打开“设置”中的“仓库标价”，分别点两种色块预览效果，点“保存颜色”。“恢复默认颜色”可还原蓝色和红色。' },
        { title: '刷新或关闭', text: '滚动仓库或移动物品后重新截图。按 {stashPrice} 关闭全部价格标签，进入战局也会自动关闭。在设置 → 仓库标价选择按键关闭或定时自动消失，填写 1–600 秒并点“保存方式”。计时从标签出现开始，新结果重新计时，快捷键仍可提前关闭。' }
      ],
      tip: '文字被遮挡、图标相似时可能漏识别。价格使用缓存，过期后会在后台刷新。出售前请核对游戏内报价。'
    },
    {
      id: 'price', nav: '悬停查价', icon: 'camera',
      title: '查看鼠标指向的单件物品',
      intro: '先让游戏显示完整的物品名称，再用游戏内截图键查询。价格浮窗会在鼠标附近短暂显示。',
      gallery: [
        { image: 'quote', alt: '以显卡为例，悬停浮窗显示物品名、价格来源和金额', caption: '单件查价示例 · 金额仅用于演示。' },
        { image: 'price', alt: '价格浮窗显示时间输入框、保存和恢复默认按钮', caption: '设置 → 价格浮窗显示时间 · 默认 1 秒，可设为 0.5 至 10 秒。', after: 2 }
      ],
      steps: [
        { title: '悬停后截图', text: '将鼠标停在目标物品上，等名称提示完整出现再截图。识别会优先读取完整名称框，避免将同品牌钥匙和臂带混淆。没弹出名称时会尝试按鼠标所在格的短名和图标匹配。仓库里图标相似、无法确认的物品，可悬停显示完整名称后单独查价。' },
        { title: '核对名称和来源', text: '先看浮窗识别出的名称，再看商人或跳蚤市场报价。如果名称不对，移开遮挡后重新悬停截图。' },
        { title: '延长阅读时间', text: '在“设置”找到“价格浮窗显示时间”，按 0.1 秒调整并保存。结果或错误提示出现后才开始计时，查询过程不计时。' }
      ],
      tip: '这个时间只影响单件浮窗。仓库整批标价的消失方式在“仓库标价”中单独设置。'
    },
    {
      id: 'helper', nav: '日志同步与悬浮窗', icon: 'refresh',
      title: '日志自动同步与悬浮窗控制',
      intro: '任务进度由本地游戏日志驱动：日志写入后，页面会在几秒内自动更新当前模式的任务状态；也可在常规模式底部点“手动同步”立即强制重读。',
      image: 'helper',
      imageAlt: '页面底部工具栏的日志同步、手动同步、锁定鼠标、定时清理和清空截图按钮',
      caption: '① 日志同步开关　② 手动同步　③ 锁定鼠标并置顶。左侧可清空截图或设置定时清理。',
      steps: [
        { title: '日志自动同步与手动同步', text: '保持“日志同步：开”。助手读取 push-notifications 日志，自动标记已完成、已接取 / 进行中和已失败，并自动识别 PVP / PVE；通常几秒内就会生效。若进度看起来没有更新，点底部的“手动同步”：它会立即强制重新读取当前日志并应用最新事件，自动同步关闭时也可用，不会清空已手动修改的任务标记。' },
        { title: '锁定鼠标', text: '专注模式始终置顶，解锁后可以拖动地图。常规和定位模式只在锁定时置顶。按 {lock} 切换鼠标穿透。切回游戏时，工具会检查地图和价格浮窗是否被游戏遮住。独占全屏看不到浮窗时，请在游戏里选择无边框全屏。' },
        { title: '定时清理截图', text: '“定时清理”可以设为关闭、每 1 小时、每 6 小时、每 1 天或每 3 天。默认关闭，只清理游戏截图，不影响任务进度。' },
        { title: '清空截图', text: '“清空截图”会永久删除游戏截图目录里的全部截图，请谨慎使用。截图只用于底图定位与价格查询，不再用于识别任务。' }
      ],
      tip: '底部工具栏只有在桌面助手已连接时显示。日志或截图路径异常时，可在启动路径检查里修复，也可到右上角“设置与进度”里用“自动识别路径 / 更改路径”处理。'
    },
    {
      id: 'settings', nav: '关闭、路径与更新', icon: 'shield',
      title: '窗口关闭方式、路径与更新',
      intro: '“设置与进度”窗口里可以改价格浮窗显示时间、快捷键、游戏截图目录、游戏日志目录、自动更新和进度备份。',
      gallery: [
        { image: 'settings', alt: '设置中的快捷键、鼠标、仓库标价、价格浮窗、路径与更新入口', caption: '上方可设置维护提醒和关闭方式。示例路径仅供参考，请使用自己的游戏目录。' },
        { image: 'closechoice', alt: '首次关闭时选择最小化到系统托盘或直接退出', caption: '选择后自动记住。点取消或按 Esc 会留在当前窗口。', after: 1 },
        { image: 'tray', alt: '系统托盘的金色准星和鼠标操作', caption: '单击金色准星恢复窗口，右键打开菜单。图标可能收在 ∧ 中。', after: 1 },
        { image: 'closemode', alt: '设置中的关闭窗口时选项', caption: '设置 → 关闭窗口时。选择“下次关闭时询问”可以重新选择。', after: 2 },
        { image: 'display', alt: '自动拉伸开关与分辨率、刷新率选择', caption: '选择主屏支持的模式，打开开关后点击保存设置。', after: 3 },
        { image: 'backup', alt: '导出进度、导入进度和清除当前模式进度三个按钮', caption: '进度备份与迁移 · 导入前先导出当前进度。', after: 6 }
      ],
      steps: [
        { title: '第一次点右上角 ×', text: '选择“最小化到系统托盘”会关闭当前窗口，后台助手继续接收维护提醒。恢复窗口会重新加载已保存的进度。关闭后不弹出通知。单击任务栏右下角的金色准星，找不到时点上箭头 ∧ 查看隐藏图标。若托盘图标不可用，任务栏也不会保留窗口。此时双击程序文件即可重新打开窗口。若设置提示托盘不可用，可退出后使用发布页的安装包，装到当前用户的程序目录。选择“直接退出”会关闭窗口并停止后台助手。' },
        { title: '修改关闭方式', text: '在设置顶部找到“关闭窗口时”，选择新方式即可保存。无论当前设置如何，右键托盘图标选择“退出助手”都能彻底退出。' },
        { title: '4:3 自动拉伸', text: '在设置中选择主屏支持的分辨率和刷新率，打开开关后点保存设置。先将游戏设为无边框，并将显卡缩放设为全屏。游戏运行时会立即切换，退出游戏、关闭功能或退出工具后恢复。托盘运行也有效。圆形专注地图会自动补偿横向拉伸。' },
        { title: '设置价格浮窗显示时间', text: '在“价格浮窗显示时间”输入 0.5–10 秒（步进 0.1），默认 1 秒；点“保存”立即生效并写入本机配置。“恢复默认 1 秒”可以一键还原。只在最终价格或错误结果出现后计时，“查询中”不计时。' },
        { title: '检查版本更新', text: '点“检查更新”。有新版本时可选择“GitHub 直接更新（官方线路）”或“镜像更新（无需科学上网）”，两种方式都会校验 SHA-256。点“暂不更新”只会跳过本次运行，下次启动仍会提醒，不会永久忽略该版本。' },
        { title: '自动识别或更改路径', text: '游戏截图目录和游戏日志目录各有“自动识别路径 / 更改路径”。启动时会自动检查两项目录；任一无效会弹出“启动路径检查”。自动识别或手动选择且两项都通过后，窗口自动关闭并恢复正常使用；仍有问题会继续提示。日志目录需包含 backend 与 push-notifications 日志。' },
        { title: '导出进度', text: '在“进度备份与迁移”点“导出进度”生成 JSON 备份，里面包含 PVP 和 PVE 两边的任务标记、携行勾选和日志同步记录。' },
        { title: '导入或清除进度', text: '换电脑时用“导入进度”恢复，导入会覆盖当前本机进度；“清除当前模式进度”只清除当前模式的任务状态和携行勾选，不会改动另一模式的进度。' }
      ],
      tip: '路径修复后会自动保存。如果暂时关闭启动检查，顶部仍会显示“路径检查”提示条，可随时点“立即处理”。进度保存在当前浏览器配置中，换电脑前建议先导出备份。'
    }
  ];

  const ICONS = {
    check: '<path d="m5 12 4 4L19 6"/>',
    target: '<circle cx="12" cy="12" r="8"/><circle cx="12" cy="12" r="3"/><path d="M12 2v3M12 19v3M2 12h3M19 12h3"/>',
    map: '<path d="M14.1 5.6a2 2 0 0 0 1.8 0l3.7-1.8A1 1 0 0 1 21 4.6v12.8a1 1 0 0 1-.6.9l-4.5 2.3a2 2 0 0 1-1.8 0l-4.2-2.1a2 2 0 0 0-1.8 0l-3.7 1.8A1 1 0 0 1 3 19.4V6.6a1 1 0 0 1 .6-.9l4.5-2.3a2 2 0 0 1 1.8 0z"/><path d="M15 5.8v15M9 3.2v15"/>',
    key: '<path d="m15.5 7.5 2.3 2.3a1 1 0 0 0 1.4 0l2.1-2.1a1 1 0 0 0 0-1.4L19 4"/><path d="m21 2-9.6 9.6"/><circle cx="7.5" cy="15.5" r="5.5"/>',
    box: '<path d="M21 8a2 2 0 0 0-1-1.7l-7-4a2 2 0 0 0-2 0l-7 4A2 2 0 0 0 3 8v8a2 2 0 0 0 1 1.7l7 4a2 2 0 0 0 2 0l7-4A2 2 0 0 0 21 16z"/><path d="m3.3 7 8.7 5 8.7-5"/><path d="M12 22V12"/>',
    pin: '<path d="M12 17v5"/><path d="M9 10.8a2 2 0 0 1-1.1 1.8l-1.8.9A2 2 0 0 0 5 15.2V16a1 1 0 0 0 1 1h12a1 1 0 0 0 1-1v-.8a2 2 0 0 0-1.1-1.8l-1.8-.9A2 2 0 0 1 15 10.8V7h1a1 1 0 0 0 0-2H8a1 1 0 0 0 0 2h1z"/>',
    lock: '<rect x="4" y="11" width="16" height="10" rx="2"/><path d="M8 11V7a4 4 0 0 1 8 0v4"/>',
    flag: '<path d="M5 21V4"/><path d="M5 5h12l-3 4 3 4H5"/>',
    alert: '<path d="M12 3 2.5 20h19z"/><path d="M12 9v5"/><path d="M12 17h.01"/>',
    x: '<path d="M6 6l12 12M18 6 6 18"/>',
    chevron: '<path d="m6 9 6 6 6-6"/>',
    chevronRight: '<path d="m9 6 6 6-6 6"/>',
    arrowLeft: '<path d="M19 12H5"/><path d="m11 18-6-6 6-6"/>',
    search: '<circle cx="11" cy="11" r="7"/><path d="m21 21-4.3-4.3"/>',
    copy: '<rect x="9" y="9" width="12" height="12" rx="2"/><path d="M5 15V5a2 2 0 0 1 2-2h10"/>',
    external: '<path d="M15 3h6v6"/><path d="M10 14 21 3"/><path d="M18 13v6a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h6"/>',
    backpack: '<path d="M6 8a6 6 0 0 1 12 0v12a1 1 0 0 1-1 1H7a1 1 0 0 1-1-1z"/><path d="M9 8V5a3 3 0 0 1 6 0v3"/><path d="M9 13h6"/><path d="M9 17h6"/>',
    download: '<path d="M12 3v12"/><path d="m7 10 5 5 5-5"/><path d="M5 21h14"/>',
    upload: '<path d="M12 21V9"/><path d="m7 14 5-5 5 5"/><path d="M5 3h14"/>',
    trash: '<path d="M4 7h16"/><path d="M10 11v6M14 11v6"/><path d="m6 7 1 13h10l1-13"/><path d="M9 7V4h6v3"/>',
    refresh: '<path d="M3 12a9 9 0 0 1 15-6l3 3"/><path d="M21 3v6h-6"/><path d="M21 12a9 9 0 0 1-15 6l-3-3"/><path d="M3 21v-6h6"/>',
    info: '<circle cx="12" cy="12" r="9"/><path d="M12 11v5"/><path d="M12 8h.01"/>',
    grip: '<circle cx="9" cy="6" r="1"/><circle cx="15" cy="6" r="1"/><circle cx="9" cy="12" r="1"/><circle cx="15" cy="12" r="1"/><circle cx="9" cy="18" r="1"/><circle cx="15" cy="18" r="1"/>',
    list: '<path d="M8 6h13M8 12h13M8 18h13"/><path d="M3 6h.01M3 12h.01M3 18h.01"/>',
    gift: '<rect x="3" y="8" width="18" height="4" rx="1"/><path d="M12 8v13"/><path d="M5 12v7a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2v-7"/><path d="M7.5 8a2.5 2.5 0 0 1 0-5C11 3 12 8 12 8s1-5 4.5-5a2.5 2.5 0 0 1 0 5"/>',
    clock: '<circle cx="12" cy="12" r="9"/><path d="M12 7v5l3.2 1.9"/>',
    user: '<circle cx="12" cy="8" r="4"/><path d="M4 21a8 8 0 0 1 16 0"/>',
    camera: '<path d="M4 8h3l2-3h6l2 3h3v11H4z"/><circle cx="12" cy="13" r="3.5"/>',
    stop: '<rect x="6" y="6" width="12" height="12" rx="1.5"/>',
    shield: '<path d="M12 3 4.5 6v6c0 4.5 3 7.5 7.5 9 4.5-1.5 7.5-4.5 7.5-9V6z"/>',
    unlock: '<rect x="4" y="11" width="16" height="10" rx="2"/><path d="M8 11V7a4 4 0 0 1 7.5-2"/>',
    arrowUp: '<path d="M12 19V5"/><path d="m6 11 6-6 6 6"/>',
    arrowDown: '<path d="M12 5v14"/><path d="m6 13 6 6 6-6"/>'
  };

  function icon(name, cls = '') {
    return `<svg class="ic ${cls}" viewBox="0 0 24 24" aria-hidden="true">${ICONS[name] || ICONS.info}</svg>`;
  }
  function esc(value) {
    return String(value == null ? '' : value).replace(/[&<>"']/g, ch => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[ch]));
  }
  function clamp(n, lo, hi) { return Math.min(hi, Math.max(lo, n)); }
  function numberFormat(n) { return new Intl.NumberFormat('zh-CN').format(Number(n) || 0); }
  function formatByteSize(bytes) {
    const n = Math.max(0, Number(bytes) || 0);
    if (n >= 1073741824) return (n / 1073741824).toFixed(2) + ' GB';
    if (n >= 1048576) return (n / 1048576).toFixed(1) + ' MB';
    if (n >= 1024) return Math.round(n / 1024) + ' KB';
    return Math.round(n) + ' B';
  }
  function repText(v) { const n = Number(v); return Number.isInteger(n) ? String(n) : n.toFixed(1); }
  const $ = (sel, root = document) => root.querySelector(sel);
  const $$ = (sel, root = document) => Array.from(root.querySelectorAll(sel));

  function traderName(id) { return (TRADER_BY_ID[id] && TRADER_BY_ID[id].n) || '未知商人'; }
  function mapName(key) { return key === 'all' ? '全地图' : (MAP_NAME_BY_KEY[key] || '未知地图'); }
  function itemInfo(id) { return ITEMS[id] || { n: id || '未知物品', i: '' }; }
  function itemName(id) { return itemInfo(id).n; }
  function itemImage(id) { return itemInfo(id).i || ''; }
  function traderAvatar(id, cls = '') {
    if (id === 'story') return `<span class="avatar story-avatar ${cls}">${icon('list')}</span>`;
    const name = traderName(id);
    return `<span class="avatar ${cls}" title="${esc(name)}"><span class="avatar-fallback">${esc((name || '?').slice(0, 1))}</span><img src="${esc(TRADER_IMG(id))}" alt="" loading="lazy" onerror="this.remove()"></span>`;
  }
  function itemIconHTML(id, cls = '') {
    const info = itemInfo(id);
    const img = info.i ? `<img src="${esc(info.i)}" alt="" loading="lazy" onerror="this.remove()">` : '';
    return `<span class="item-icon ${cls}">${img}${icon('box')}</span>`;
  }
  function packIconHTML(ids, cls = '') {
    const shown = (ids || []).slice(0, 2);
    const multi = shown.length > 1;
    const imgs = shown.map(id => {
      const url = itemImage(id);
      return url ? `<img src="${esc(url)}" alt="" loading="lazy" onerror="this.remove()">` : '';
    }).join('');
    return `<span class="pack-icon ${multi ? 'multi' : ''} ${cls}">${imgs}${icon('box')}</span>`;
  }
  function taskMapScope(t) {
    const keys = new Set(Array.isArray(t.maps) ? t.maps : []);
    (t.obj || []).forEach(o => {
      if (!o || !Array.isArray(o.maps)) return;
      o.maps.forEach(k => { if (k) keys.add(k); });
    });
    return Array.from(keys);
  }
  function mapLabelOf(t) {
    const scope = taskMapScope(t);
    if (scope.length) return scope.map(mapName).join('、');
    if (t.mapLabel) return t.mapLabel;
    return '不限制地图';
  }
  function statusText(status) {
    return { ready: '前置已满足', tracked: '已接取', locked: '前置未齐', done: '已完成', failed: '已失败' }[status] || status;
  }

  /* ------------------------------------------------------------------------
     State & derived data
     ------------------------------------------------------------------------ */
  function defaultState() {
    return {
      mode: 'pvp',
      tab: 'prep',
      maps: { pvp: 'customs', pve: 'customs' },
      done: { pvp: {}, pve: {} },
      tracked: { pvp: {}, pve: {} },
      failed: { pvp: {}, pve: {} },
      deferred: { pvp: {}, pve: {} },
      storyCurrent: { pvp: {}, pve: {} },
      storySteps: { pvp: {}, pve: {} },
      priority: { pvp: {}, pve: {} },
      storyColor:'#e63946', plotColor:'#ffcf30',
      priorityColor: '#328bff',
      pack: { pvp: {}, pve: {} },
      synced: {}
    };
  }

  function normalizeSavedState(raw) {
    const out = defaultState();
    if (!raw || typeof raw !== 'object') return out;
    const src = raw.data && typeof raw.data === 'object' ? raw.data : raw;
    if (/^#[0-9a-f]{6}$/i.test(src.storyColor)) out.storyColor=src.storyColor;
    if (/^#[0-9a-f]{6}$/i.test(src.plotColor)) out.plotColor=src.plotColor;
    if (/^#[0-9a-f]{6}$/i.test(src.priorityColor)) out.priorityColor = src.priorityColor;
    if (MODES.includes(src.mode)) out.mode = src.mode;
    if (src.tab === 'prep' || src.tab === 'maps' || src.tab === 'deferred' || src.tab === 'story') out.tab = src.tab;
    MODES.forEach(mode => {
      if (src.maps && typeof src.maps[mode] === 'string' && (src.maps[mode] === 'all' || MAP_BY_KEY[src.maps[mode]])) out.maps[mode] = src.maps[mode];
      ['done', 'tracked', 'failed', 'deferred', 'priority'].forEach(key => {
        const srcMap = src[key] && src[key][mode];
        if (srcMap && typeof srcMap === 'object') {
          const tasks = DATA.tasks[mode] || {};
          Object.keys(srcMap).forEach(id => { if (srcMap[id] && (tasks[id] || /^[a-f0-9]{24}$/.test(id))) out[key][mode][id] = key === 'tracked' && srcMap[id] === 'planned' ? 'planned' : true; });
        }
      });
      for (const chapter of story.chapters) for (const o of chapter.obj) {
        if (src.storyCurrent?.[mode]?.[o.id] === true) out.storyCurrent[mode][o.id] = true;
        if (src.storySteps?.[mode]?.[o.id] === true) out.storySteps[mode][o.id] = true;
      }
      if (src.pack && src.pack[mode] && typeof src.pack[mode] === 'object') {
        const pm = src.pack[mode];
        Object.keys(pm).forEach(mk => {
          if (MAP_BY_KEY[mk] && pm[mk] && typeof pm[mk] === 'object') {
            out.pack[mode][mk] = {};
            Object.keys(pm[mk]).forEach(k => { if (pm[mk][k]) out.pack[mode][mk][k] = true; });
          }
        });
      }
    });
    if (src.synced && typeof src.synced === 'object') {
      Object.keys(src.synced).forEach(k => { if (src.synced[k]) out.synced[k] = true; });
    }
    return out;
  }

  function loadState() {
    try {
      const raw = localStorage.getItem(STORAGE_KEY);
      if (!raw) return defaultState();
      return normalizeSavedState(JSON.parse(raw));
    } catch (err) {
      console.warn('读取本地进度失败', err);
      return defaultState();
    }
  }
  function exportableState(s = state) {
    return {
      mode: s.mode, tab: s.tab, maps: s.maps,
      done: s.done, tracked: s.tracked, failed: s.failed, deferred: s.deferred, storyCurrent: s.storyCurrent, storySteps: s.storySteps, priority: s.priority, storyColor:s.storyColor, plotColor:s.plotColor, priorityColor: s.priorityColor, pack: s.pack, synced: s.synced
    };
  }
  function saveState() {
    try { localStorage.setItem(STORAGE_KEY, JSON.stringify(exportableState())); }
    catch (err) { console.warn('保存本地进度失败', err); }
  }

  let hadSavedState = false;
  try { hadSavedState = !!localStorage.getItem(STORAGE_KEY); } catch (err) {}
  let state = loadState();
  if (hadSavedState) saveState();
  let derived = null;
  const ui = {
    filters: { status: 'all', trader: '', search: '', sort: 'smart', core: false, kappa: false, keys: false, items: false, mapOnly: false },
    limit: 40,
    drawerId: null,
    drawerStack: [],
    drawerScroll: 0,
    modal: null,
    tutorialIndex: 0,
    lastFocus: null,
    searchCache: { pvp: {}, pve: {} },
    helper: null,
    helperStatusTimer: null,
    helperLogTimer: null,
    helperLogBusy: false,
    helperManualSyncing: false,
    bgOpacityTimer: null,
    bgOpacityApplySeq: 0,
    bgOpacityValue: 0,
    bgOpacityPending: false,
    bgOpacityDockOpen: false,
    bgOpacityDockTimer: null,
    focusOpacitySyncPending: null,
    pureMapSyncBusy: false,
    pureMapSyncWanted: false,
    updateCheckStarted: false,
    updateChecking: false,
    updateInfo: null,
    updateSkippedVersion: '',
    pathCheckPrompted: false,
    pathHealthRenderKey: '',
    updateInstalling: false,
    updatePollTimer: null,
    screenshotBusy: false,
    profilePrefill: null,
    mapView: null,
    mapRenderedKey: '',
    mapImageSeq: 0,
    mapDrag: null,
    mapResizeTimer: null,
    mapLabelSelections: loadMapLabelSelections(),
    mapLabelListOpen: false,
    mapCurrentTasksOnly: false,
    listCollapseTimers: {},
    playerFix: null,
    liveMapSession: '',
    liveMapHandledSeq: 0,
    liveRaidId: '',
    autoFocusedRaidId: '',
    autoFocusSuppressedRaidId: (() => {
      try { return localStorage.getItem(RAID_AUTO_FOCUS_STORAGE_KEY) || ''; }
      catch (err) { return ''; }
    })(),
    raidFocus: false,
    raidFocusMapKey: '',
    raidFocusTaskIds: [],
    raidExpandedTaskIds: [],
    raidSidebarCollapsed: true,
    priorityOnly: false,
    raidMapOnly: false,
    helperMapOnlySeq: null,
    packExpandedKeys: [],
    packExpandedContext: '',
    packExtraOpen: false
  };

  function currentMode() { return state.mode; }
  function currentMap() { return state.maps[state.mode] || 'customs'; }
  function activeCountForMap(key) { return key === 'all' ? (derived.allCount || 0) : (derived.mapCounts[key] || 0); }
  function currentTasks() { return DATA.tasks[state.mode]; }
  function currentOrder() { return DATA.order[state.mode] || []; }
  function isDone(id) { return !!state.done[currentMode()][id]; }
  function isAccepted(id) { return statusOf(id) === 'tracked' && !isDeferred(id); }
  function acceptedTasks() { return derived.acceptedIds.map(id => currentTasks()[id]); }
  function isFailed(id) { return !!state.failed[currentMode()][id]; }
  function isPriority(id) {
    return !!id && !!state.priority[state.mode][id] && isAccepted(id);
  }
  function priorityButton(t) {
    if (!isAccepted(t.id) || isNonRaidTask(t)) return '';
    const on = isPriority(t.id);
    return `<button type="button" class="priority-btn" data-priority="${esc(t.id)}" aria-pressed="${on}">${on ? '不再专注此任务' : '专注此任务'}</button>`;
  }
  function priorityList(tasks) {
    const selected = tasks.filter(t => isPriority(t.id));
    return `<section class="priority-panel" aria-label="专注列表">
      <h2>${icon('target')}专注列表 <span class="section-count">${selected.length}</span></h2>
      ${selected.length ? selected.map(t => `<div class="priority-row"><button class="priority-name" type="button" data-open-task="${esc(t.id)}">${esc(t.name)}</button>${priorityButton(t)}</div>`).join('') : '<p>在任务列表点击“专注此任务”，地图上对应的标记会变色。</p>'}
    </section>`;
  }
  function setPriorityColor(value) {
    if (!/^#[0-9a-f]{6}$/i.test(value)) return;
    state.priorityColor = value;
    document.documentElement.style.setProperty('--priority', value);
    saveState();
    if (state.tab === 'maps') renderMapOverlays(true);
  }
  function isDeferred(id) { return !!(state.deferred[currentMode()] && state.deferred[currentMode()][id]); }

  function objectiveApplies(o, mapKey) {
    if (o?.chapter && (state.storySteps[state.mode][o.id] ||
      (!state.storyCurrent[state.mode][o.id] && currentTasks()[o.chapter]?.obj.some(step=>state.storyCurrent[state.mode][step.id])))) return false;
    if (!o || !o.raid) return false;
    if (mapKey === 'all') return true;
    return !o.maps || o.maps.length === 0 || o.maps.includes(mapKey);
  }
  function taskAppliesToMap(t, mapKey) {
    if (t.story) return t.obj.some(o => objectiveApplies(o,mapKey));
    if (mapKey === 'all') {
      if (t.obj && t.obj.length) return t.obj.some(o => o.raid);
      return true;
    }
    const scope = taskMapScope(t);
    if (scope.length && !scope.includes(mapKey)) return false;
    if (t.obj && t.obj.length) return t.obj.some(o => objectiveApplies(o, mapKey));
    return !t.maps || t.maps.length === 0 || t.maps.includes(mapKey);
  }
  function isNonRaidTask(t) {
    return !!(t.obj && t.obj.length) && !t.obj.some(o => o.raid);
  }
  function applicableObjectives(t, mapKey) {
    if (!t.obj || !t.obj.length) return [];
    return t.obj.filter(o => objectiveApplies(o, mapKey));
  }
  function objectivePlain(o) {
    return o.t + (o.n ? ` ×${o.n}` : '');
  }
  function objectiveTextHTML(o) {
    return esc(o.t) + (o.n ? ` <span class="obj-extra">×${o.n}</span>` : '');
  }
  function multiLocationObjectiveGroups(t) {
    const objectives = (t.obj || []).filter(o => o && o.t);
    if (!objectives.length) return [];
    const singleMaps = new Set(objectives.filter(o => o.raid && Array.isArray(o.maps) && o.maps.length === 1).map(o => o.maps[0]));
    if (singleMaps.size < 2) return [];
    const groups = [];
    const byKey = {};
    objectives.forEach(o => {
      const maps = Array.isArray(o.maps) ? o.maps.filter(Boolean) : [];
      let key, label, note = '';
      if (maps.length === 1) {
        key = 'map:' + maps[0]; label = mapName(maps[0]);
      } else if (maps.length > 1) {
        key = 'multi'; label = '多地可选'; note = maps.map(mapName).join('、');
      } else if (!o.raid) {
        key = 'nonraid'; label = '战局外 / 不限地点';
      } else {
        key = 'any'; label = '不限地点';
      }
      if (!byKey[key]) { byKey[key] = { key, label, note, objectives: [] }; groups.push(byKey[key]); }
      byKey[key].objectives.push(o);
    });
    const rank = key => key.indexOf('map:') === 0 ? 0 : (key === 'multi' ? 1 : (key === 'any' ? 2 : 3));
    groups.sort((a, b) => rank(a.key) - rank(b.key));
    return groups;
  }
  function locationObjectiveGroupsHTML(groups) {
    return `<div class="location-objective-groups">${groups.map(group => `<section class="location-objective-group">
      <div class="location-objective-head"><span class="location-objective-badge">${icon('map')}</span><strong>${esc(group.label)}</strong><span class="location-objective-count">${group.objectives.length} 项</span></div>
      ${group.note ? `<div class="location-objective-note">多地可选：${esc(group.note)}</div>` : ''}
      <ol class="objective-numbered location-objective-list">${group.objectives.map((o, i) => `<li><span class="obj-num">${i + 1}</span><span>${objectiveTextHTML(o)}${o.optional ? ' <span class="tag">可选</span>' : ''}</span></li>`).join('')}</ol>
    </section>`).join('')}</div>`;
  }

  function reqInfo(r, ctx) {
    const pt = ctx.tasks[r.id];
    if (!pt) {
      return { missing: true, ok: true, name: r.name || '未知任务', state: '需确认', stateClass: 'info', reason: '', stateRaw: '' };
    }
    const st = (r.st && r.st.length) ? r.st : ['complete'];
    const hasC = st.includes('complete'), hasA = st.includes('active'), hasF = st.includes('failed');
    const done = !!ctx.done[r.id], failed = !!ctx.failed[r.id];
    const active = !!ctx.active.has(r.id) && !done && !failed;
    const ok = (hasC && done) || (hasA && active) || (hasF && failed);
    let state = '', reason = '', stateRaw = '';
    if (hasF && !hasC && !hasA) {
      state = failed ? '已失败' : '需前置失败';
      reason = failed ? '' : `需让前置「${pt.name}」处于失败状态`;
      stateRaw = failed ? 'failed' : '';
    } else if (hasC && !hasA && !hasF) {
      state = done ? '已完成' : '未完成';
      reason = done ? '' : `完成前置「${pt.name}」`;
      stateRaw = done ? 'complete' : '';
    } else if (hasA && !hasC && !hasF) {
      state = done ? '已完成（需保持进行中）' : (active ? '进行中' : '未接取');
      reason = done ? `需保持前置「${pt.name}」进行中，但它已完成` : (active ? '' : `接取前置「${pt.name}」`);
      stateRaw = done ? 'complete' : (active ? 'active' : '');
    } else if (hasC && hasA && !hasF) {
      state = done ? '已完成' : (active ? '进行中' : '待满足');
      reason = (done || active) ? '' : `完成或接取前置「${pt.name}」`;
      stateRaw = done ? 'complete' : (active ? 'active' : '');
    } else if (hasC && hasF && !hasA) {
      state = done ? '已完成' : (failed ? '已失败' : '待满足');
      reason = (done || failed) ? '' : `完成前置「${pt.name}」（或使其失败）`;
      stateRaw = done ? 'complete' : (failed ? 'failed' : '');
    } else {
      state = ok ? '已满足' : '待满足';
      reason = ok ? '' : `满足前置「${pt.name}」的条件`;
    }
    return { missing: false, ok, pt, name: pt.name, state, stateClass: ok ? 'ok' : 'no', reason, stateRaw };
  }

  function evalGate(t, ctx) {
    const reasons = [];
    const warnings = [];
    (t.rep || []).forEach(x => {
      warnings.push(`还需在游戏内确认 ${traderName(x.tr)} 声望 ${x.cmp || '>='} ${repText(x.v)}`);
    });
    (t.req || []).forEach(r => {
      const info = reqInfo(r, ctx);
      if (info.missing) warnings.push(`前置「${info.name}」未包含在当前模式数据中，未计入门槛`);
      else if (!info.ok) reasons.push({ k: 'task', text: info.reason });
    });
    return { ok: reasons.length === 0, reasons, warnings };
  }

  function computeDerived() {
    const mode = state.mode;
    const tasks = DATA.tasks[mode] || {};
    const order = (DATA.order[mode] || []).filter(id => tasks[id]);
    const done = state.done[mode], tracked = state.tracked[mode], failed = state.failed[mode];
    const ctx = { tasks, done, tracked, failed, active: new Set(), gates: {} };
    order.forEach(id => { if (tracked[id] === true && !done[id] && !failed[id]) ctx.active.add(id); });
    let changed = true, guard = 0;
    while (changed && guard < 3000) {
      changed = false; guard++;
      order.forEach(id => {
        if (done[id] || failed[id] || ctx.active.has(id)) return;
        if (evalGate(tasks[id], ctx).ok) { ctx.active.add(id); changed = true; }
      });
    }
    const status = {};
    order.forEach(id => {
      if (done[id]) status[id] = 'done';
      else if (failed[id]) status[id] = 'failed';
      else if (ctx.active.has(id)) status[id] = tracked[id] === true ? 'tracked' : 'ready';
      else status[id] = 'locked';
    });
    ctx.status = status;
    order.forEach(id => { ctx.gates[id] = evalGate(tasks[id], ctx); });
    const mapCounts = {};
    DATA.maps.forEach(m => { mapCounts[m.k] = 0; });
    const acceptedIds = order.filter(id => status[id] === 'tracked' && !state.deferred[mode][id]);
    let allCount = 0;
    acceptedIds.forEach(id => {
      DATA.maps.forEach(m => { if (taskAppliesToMap(tasks[id], m.k)) mapCounts[m.k]++; });
      if (taskAppliesToMap(tasks[id], 'all')) allCount++;
    });
    ctx.order = order;
    ctx.mapCounts = mapCounts;
    ctx.acceptedIds = acceptedIds;
    ctx.trackedCount = acceptedIds.length;
    ctx.allCount = allCount;
    ctx.mode = mode;
    ctx.currentMap = state.maps[mode] || 'customs';
    return ctx;
  }

  function recompute() { derived = computeDerived(); }
  function statusOf(id) { return derived.status[id] || 'locked'; }
  function gateOf(id) { return derived.gates[id] || { ok: false, reasons: [], warnings: [] }; }
  function isMapActionable(t) { const st = statusOf(t.id); return !isDeferred(t.id) && (st === 'ready' || st === 'tracked') && taskAppliesToMap(t, currentMap()); }

  /* ------------------------------------------------------------------------
     Filtering and sorting
     ------------------------------------------------------------------------ */
  function taskHaystack(t) {
    const mode = state.mode;
    if (ui.searchCache[mode][t.id]) return ui.searchCache[mode][t.id];
    const parts = [t.name, t.en, t.story ? '主线任务 剧情章节' : '', t.intro, ...(t.wobj || [])];
    (t.cols || []).forEach(c => parts.push(itemName(c.id), ...(c.tags || [])));
    (t.keys || []).forEach(k => parts.push(itemName(k.id)));
    (t.use || []).forEach(u => parts.push(itemName(u.id), ...(u.tags || [])));
    (t.start || []).forEach(s => parts.push(itemName(s.id)));
    Object.values(t.km || {}).forEach(arr => (arr || []).forEach(id => parts.push(itemName(id))));
    (t.obj || []).forEach(o => parts.push(o.t));
    const s = parts.join(' ').toLowerCase();
    ui.searchCache[mode][t.id] = s;
    return s;
  }
  function taskHasKeys(t) {
    return (t.keys && t.keys.length) || Object.values(t.km || {}).some(arr => arr && arr.length);
  }
  function taskHasItems(t) {
    return (t.cols && t.cols.length) || (t.use && t.use.length) || (t.obj || []).some(o => o.bring);
  }
  function matchesSearch(t, query) {
    if (!query || !query.trim()) return true;
    const hay = taskHaystack(t);
    return query.toLowerCase().split(/\s+/).filter(Boolean).every(tok => hay.includes(tok));
  }
  function sortTasks(list) {
    const sort = ui.filters.sort;
    const statusRank = { tracked: 0, ready: 1, locked: 2, done: 3, failed: 4 };
    const byName = (a, b) => a.name.localeCompare(b.name, 'zh-Hans-CN');
    const byTrader = (a, b) => (TRADER_INDEX[a.tr] ?? 99) - (TRADER_INDEX[b.tr] ?? 99);
    const arr = list.slice();
    if (sort === 'level-desc') arr.sort((a, b) => b.lv - a.lv || byTrader(a, b) || byName(a, b));
    else if (sort === 'smart') {
      const query = ui.filters.search.trim().toLowerCase();
      const rank = t => {
        if (!query) return 0;
        const names = [t.name, t.en].filter(Boolean).map(n => n.toLowerCase());
        if (names.includes(query)) return 0;
        if (names.some(n => n.startsWith(query))) return 1;
        return names.some(n => n.includes(query)) ? 2 : 3;
      };
      arr.sort((a, b) => rank(a) - rank(b) || byStatus(a, b));
      function byStatus(a, b) {
        const sa = statusRank[statusOf(a.id)] ?? 9, sb = statusRank[statusOf(b.id)] ?? 9;
        if (sa !== sb) return sa - sb;
        const ma = isMapActionable(a) ? 0 : 1, mb = isMapActionable(b) ? 0 : 1;
        if (ma !== mb) return ma - mb;
        return a.lv - b.lv || byTrader(a, b) || byName(a, b);
      }
    }
    else if (sort === 'trader') arr.sort((a, b) => byTrader(a, b) || a.lv - b.lv || byName(a, b));
    else if (sort === 'name') arr.sort(byName);
    else arr.sort((a, b) => a.lv - b.lv || byTrader(a, b) || byName(a, b));
    return arr;
  }
  function getFilteredTasks() {
    const f = ui.filters;
    if (!f.trader && !f.search.trim()) return [];
    const mapKey = currentMap();
    let arr = (DATA.order[state.mode] || []).map(id => currentTasks()[id]).filter(Boolean);
    arr = arr.filter(t => {
      if(t.story)return false;
      const st = statusOf(t.id);
      if (f.status === 'incomplete' && (st === 'done' || st === 'failed')) return false;
      if (f.status !== 'all' && f.status !== 'incomplete' && st !== f.status) return false;
      if (f.trader && t.tr !== f.trader) return false;
      if (f.core && !t.core) return false;
      if (f.kappa && !t.kappa) return false;
      if (f.keys && !taskHasKeys(t)) return false;
      if (f.items && !taskHasItems(t)) return false;
      if (f.mapOnly) {
        if (!taskAppliesToMap(t, mapKey)) return false;
      }
      return matchesSearch(t, f.search);
    });
    return sortTasks(arr);
  }

  /* ------------------------------------------------------------------------
     Small render helpers
     ------------------------------------------------------------------------ */
  function tagsHTML(t) {
    const tags = [];
    if (t.story) return `<span class="tag amber">主线 · ${storySummary(t)}</span>`;
    if (t.core) tags.push('<span class="tag amber">核心任务</span>');
    if (t.kappa) tags.push('<span class="tag amber">Kappa</span>');
    if (t.dspt) tags.push('<span class="tag">DSPT</span>');
    if (t.fac) tags.push(`<span class="tag">${esc(t.fac)} 专属</span>`);
    return tags.join('');
  }
  function taskPreview(t) {
    if (t.fobj || !t.obj || !t.obj.length) return (t.wobj && t.wobj[0]) || '暂无目标文本';
    const os = applicableObjectives(t, currentMap());
    const first = os.find(o => !o.optional) || os[0] || null;
    return first ? objectivePlain(first) : ((t.wobj && t.wobj[0]) || '当前地图没有可推进目标');
  }
  function keyIdsAll(t) {
    const out = [];
    (t.keys || []).forEach(k => { if (k.id && !out.includes(k.id)) out.push(k.id); });
    Object.values(t.km || {}).forEach(arr => (arr || []).forEach(id => { if (id && !out.includes(id)) out.push(id); }));
    return out;
  }
  function isProvidedItem(t, id) { return (t.start || []).some(s => s.id === id); }
  function taskKeyIdsForMap(t, mapKey) {
    if (t.story) return [...new Set(applicableObjectives(t,mapKey)
      .filter(o=>!o.optional || state.storyCurrent[state.mode][o.id])
      .flatMap(o=>(o.keys || []).filter(k=>!o.keyMaps?.[k] || mapKey==='all' || mapKey===o.keyMaps[k])))];
    if (mapKey === 'all') return keyIdsAll(t);
    const km = t.km || {};
    const hasMapInfo = Object.keys(km).some(k => (km[k] || []).length);
    if (hasMapInfo) return (km[mapKey] || []).slice();
    return (t.keys || []).map(k => k.id).filter(Boolean);
  }
  function bringGroupsOf(t) {
    const out = [];
    (t.obj || []).forEach(o => {
      if (o.bring && o.bring.ids && o.bring.ids.length) out.push({ ...o.bring, maps: o.maps || [], optional: !!o.optional });
    });
    return out;
  }
  function taskBringRequirements(t, mapKey = null) {
    const byKey = new Map();
    (t.obj || []).forEach(o => {
      if (!o.bring || (o.optional && !(t.story && state.storyCurrent[state.mode][o.id]))) return;
      if (t.story && !objectiveApplies(o,mapKey||'all')) return;
      if (mapKey && mapKey !== 'all' && !(o.raid && (!o.maps || !o.maps.length || o.maps.includes(mapKey)))) return;
      const ids = (o.bring.ids || []).filter(Boolean);
      if (!ids.length) return;
      if (ids.every(id => isProvidedItem(t, id))) return;
      // A supplied alternative satisfies this objective without extra packing.
      if (mapKey && o.bring.any && ids.some(id => isProvidedItem(t, id))) return;
      const sortedIds = ids.slice().sort();
      const key = sortedIds.join('+') + (o.bring.any ? ':any' : '');
      let group = byKey.get(key);
      if (!group) {
        group = { key: key, ids: ids.slice(), any: !!o.bring.any, c: 0, maps: [] };
        byKey.set(key, group);
      }
      // Multiple stages can describe the same physical hand-in or repair.
      if(t.story) group.c=Math.max(group.c,o.bring.c||1);
      else group.c += o.bring.c || 1;
      (o.maps || []).forEach(mk => { if (mk && !group.maps.includes(mk)) group.maps.push(mk); });
    });
    return Array.from(byKey.values());
  }
  function mapListText(maps) {
    if (!maps || !maps.length) return '任意地图';
    return maps.map(mapName).join('、');
  }
  function countLabel(n) { return n > 0 ? String(n) : ''; }

  /* ------------------------------------------------------------------------
     Shell, map rail, quests view
     ------------------------------------------------------------------------ */
  function renderTop() {
    const mode = state.mode;
    $$('#mode-switch button').forEach(btn => btn.setAttribute('aria-pressed', String(btn.dataset.mode === mode)));
    $$('.tab-btn').forEach(btn => {
      const on = btn.dataset.tab === state.tab;
      btn.classList.toggle('is-active', on);
      btn.setAttribute('aria-selected', String(on));
    });
    const topMapCount = activeCountForMap(currentMap());
    $('#tab-count-prep').textContent = topMapCount ? String(topMapCount) : '';
    $('#tab-prep').title = `${mapName(currentMap())}：${topMapCount} 个任务可推进`;
    $('#tab-count-maps').textContent = EFT_MAPS.maps.length ? String(EFT_MAPS.maps.length) : '';
    $('#tab-maps').title = EFT_MAPS.maps.length ? `${EFT_MAPS.maps.length} 张 Wiki 互动地图` : 'Wiki 互动地图';
    const deferredCount = Object.keys(state.deferred[mode] || {}).filter(id => currentTasks()[id] && state.deferred[mode][id]).length;
    $('#tab-count-deferred').textContent = deferredCount ? String(deferredCount) : '';
    $('#tab-deferred').title = `${deferredCount} 个暂不想做的任务`;
    $('#view-story').hidden = state.tab !== 'story';
    if(state.tab==='story') $('#story-list').innerHTML=story.chapters.map(renderTaskCard).join('');
    else $('#story-list').replaceChildren();
    $('#view-quests').hidden = state.tab !== 'quests';
    $('#view-deferred').hidden = state.tab !== 'deferred';
    $('#view-prep').hidden = state.tab !== 'prep';
    $('#view-maps').hidden = state.tab !== 'maps';
    const mapDeck = $('#map-deck'); if (mapDeck) mapDeck.hidden = state.tab === 'maps' || state.tab === 'story';
    document.body.classList.toggle('raid-focus', !!ui.raidFocus);
    document.body.classList.toggle('raid-map-only', !!(ui.raidFocus && ui.raidMapOnly));
    document.body.classList.toggle('raid-sidebar-collapsed', !!(ui.raidFocus && ui.raidSidebarCollapsed));
    updatePathHealthUI();
    maybePromptStartupPathCheck();
  }
  function renderMapRail() {
    const rail = $('#map-rail');
    if (!rail) return;
    const scroll = rail.scrollLeft;
    const map = currentMap();
    const allChip = `<button type="button" class="map-chip map-chip-all ${map === 'all' ? 'is-active' : ''}" data-map="all" aria-pressed="${map === 'all'}" title="全地图总览：${derived.allCount || 0} 个可推进任务">
      <span class="map-name">全地图</span><span class="map-count ${(derived.allCount || 0) === 0 ? 'is-zero' : ''}">${derived.allCount || 0}</span>
    </button>`;
    rail.innerHTML = allChip + DATA.maps.map(m => {
      const count = derived.mapCounts[m.k] || 0;
      const on = m.k === map;
      return `<button type="button" class="map-chip ${on ? 'is-active' : ''}" data-map="${m.k}" aria-pressed="${on}" title="${esc(m.n)}：${count} 个可推进任务">
        <span class="map-name">${esc(m.n)}</span>
        <span class="map-count ${count === 0 ? 'is-zero' : ''}">${count}</span>
      </button>`;
    }).join('');
    rail.scrollLeft = scroll;
    const label = $('#filter-map-name'); if (label) label.textContent = mapName(map);
  }
  function renderTaskCard(t) {
    const st = statusOf(t.id);
    const actionable = isAccepted(t.id) && taskAppliesToMap(t, currentMap());
    const trader = traderName(t.tr);
    return `<article class="task-card task-card-minimal status-${st} ${actionable ? 'is-map-actionable' : ''}" data-task-card="${esc(t.id)}">
      <div class="task-card-body task-card-minimal-body">
        <h3 class="task-title" role="button" tabindex="0" data-open-task="${esc(t.id)}" aria-label="${esc(t.name)} · ${esc(trader)}，查看任务详情">${esc(t.name)}${t.story ? ` <small class="story-count">${storySummary(t)}</small>` : ''}</h3>
        ${st === 'done' ? '' : `<span class="search-hit-state">${st === 'ready' || st === 'locked' ? '未接取' : statusText(st)}</span>`}
        <label class="task-quick-done" title="${st === 'failed' ? '请先在任务详情中撤销失败标记' : isDone(t.id) ? '取消完成标记' : '标记为已完成'}">
          <input type="checkbox" data-done-toggle="${esc(t.id)}" ${isDone(t.id) ? 'checked' : ''} ${st === 'failed' ? 'disabled' : ''} aria-label="已完成：${esc(t.name)}">
          <span>已完成</span>
        </label>
        <span class="trader-inline task-card-trader">${traderAvatar(t.tr)}${esc(trader)}</span>
      </div>
      ${priorityButton(t)}
      <label class="task-defer-toggle${isDeferred(t.id) ? ' is-on' : ''}" title="${isDeferred(t.id) ? '取消勾选，恢复地图标记及已接取任务的下图准备显示' : '暂不想做：移到暂不想做列表，并从地图隐藏该任务的标记'}">
        <input type="checkbox" data-defer-toggle="${esc(t.id)}" ${isDeferred(t.id) ? 'checked' : ''} aria-label="${isDeferred(t.id) ? '取消暂不想做：' : '暂不想做：'}${esc(t.name)}">
        <span>暂不想做</span>
      </label>
    </article>`;
  }
  function setTaskDeferred(id, deferred) {
    const t = currentTasks()[id];
    if (!t) return;
    if (deferred) state.deferred[state.mode][id] = true;
    else delete state.deferred[state.mode][id];
    saveState(); recompute(); renderAll();
    showToast(deferred ? '已移到暂不想做：' + t.name : '已取消暂不想做：' + t.name, { type: 'success', duration: 3300 });
  }
  function renderTaskList() {
    refreshStoryCapture();
    const trader = ui.filters.trader;
    const searching = !!(trader || ui.filters.search.trim());
    $$('#trader-picker [data-quest-trader]').forEach(button => {
      button.setAttribute('aria-pressed', String(button.dataset.questTrader === trader));
    });
    const arr = getFilteredTasks();
    const listEl = $('#task-list');
    const total = arr.length;
    const shown = arr.slice(0, ui.limit);
    listEl.innerHTML = shown.map(renderTaskCard).join('');
    const empty = $('#task-empty');
    empty.hidden = total !== 0;
    if (!total) {
      empty.querySelector('h3').textContent = searching ? '没有匹配的任务' : '选择商人或输入关键词';
      empty.querySelector('p').textContent = searching ? '换个关键词，或清空筛选后重新搜索。' : '点击头像查看该商人的任务，再点一次取消选择。';
      $('#empty-clear-btn').hidden = !searching;
    }
    $('#load-more-wrap').hidden = total <= ui.limit;
    $('#view-quests .results-head').hidden = !searching;
    $('#results-count').innerHTML = !searching ? '' : `显示 <b>${shown.length}</b> / <b>${total}</b> 个任务`;
    const map = currentMap();
    $('#results-map-hint').textContent = [trader && traderName(trader), ui.filters.mapOnly && mapName(map)].filter(Boolean).join(' · ');
    $('#filter-map-name').textContent = mapName(map);
  }
  function deferredTaskList() {
    return (DATA.order[state.mode] || []).map(id => currentTasks()[id]).filter(t => t && isDeferred(t.id));
  }
  function renderDeferredView() {
    const host = $('#deferred-content');
    if (!host) return;
    const tasks = deferredTaskList();
    host.innerHTML = `<div class="page-head">
        <div class="page-head-copy">
          <p class="eyebrow">DEFERRED QUESTS</p>
          <h1>暂不想做</h1>
          <p class="lede">勾选任务可将其移到此处并从地图隐藏标记；取消勾选则恢复已接取任务的显示。PVP / PVE 分开保存。</p>
        </div>
      </div>
      <section class="results deferred-results" aria-label="暂不想做的任务">
        <div class="results-head"><div class="results-copy"><span class="results-count">共 <b>${tasks.length}</b> 个暂不想做任务</span></div></div>
        ${tasks.length ? `<div class="task-list" id="deferred-task-list">${tasks.map(renderTaskCard).join('')}</div>` : `<div class="empty-state" id="deferred-empty"><div class="empty-icon" aria-hidden="true">${icon('list')}</div><h3>暂时没有暂不想做的任务</h3><p>在任务搜索或下图准备中勾选“暂不想做”，任务会移到这里并从地图上隐藏。</p></div>`}
      </section>`;
  }
  function renderQuestView() {
    renderTaskList();
  }

  /* ------------------------------------------------------------------------
     Packing model and preparation view
     ------------------------------------------------------------------------ */
  function ensurePackMap(mapKey, create = false) {
    const mode = state.mode;
    let byMap = state.pack[mode];
    if (!byMap) { if (!create) return {}; byMap = state.pack[mode] = {}; }
    if (!byMap[mapKey]) { if (!create) return {}; byMap[mapKey] = {}; }
    return byMap[mapKey];
  }
  function addUniqueTask(tasks, task) {
    if (!task || !task.name) return;
    if (!tasks.some(x => x.id === task.id)) tasks.push({ id: task.id, name: task.name });
  }
  function addTaskContribution(tasks, task, count) {
    if (!task || !task.name) return;
    const amount = Math.max(1, Number(count) || 1);
    let ref = tasks.find(x => x.id === task.id);
    if (!ref) { ref = { id: task.id, name: task.name, c: 0 }; tasks.push(ref); }
    ref.c = (Number(ref.c) || 0) + amount;
  }
  function buildPackModel(focus, mapKey) {
    const packState = ensurePackMap(mapKey, false);
    const keys = new Map(), brings = new Map(), collects = new Map();
    focus.forEach(t => {
      taskKeyIdsForMap(t, mapKey).forEach(kid => {
        if (isProvidedItem(t, kid)) return;
        if (!keys.has(kid)) keys.set(kid, { id: kid, key: 'key:' + kid, tasks: [] });
        addUniqueTask(keys.get(kid).tasks, t);
      });
      taskBringRequirements(t, mapKey).forEach(g => {
        const ids = g.ids.filter(Boolean).slice().sort();
        const key = 'bring:' + ids.join('+') + (g.any ? ':any' : '');
        if (!brings.has(key)) brings.set(key, { ids: g.ids.slice(), any: !!g.any, c: 0, key, tasks: [] });
        const b = brings.get(key); b.c += g.c; addTaskContribution(b.tasks, t, g.c);
      });
      (t.cols || []).forEach(c => {
        if (!c.id || isProvidedItem(t, c.id)) return;
        if (!collects.has(c.id)) collects.set(c.id, { id: c.id, c: 0, fir: !!c.fir, tags: c.tags || [], key: 'collect:' + c.id, tasks: [] });
        const col = collects.get(c.id); col.c += c.c || 1; col.fir = col.fir || !!c.fir; addTaskContribution(col.tasks, t, c.c || 1);
      });
    });
    const toRows = map => Array.from(map.values()).sort((a, b) => a.tasks.length - b.tasks.length || itemName(a.id || (a.ids && a.ids[0])).localeCompare(itemName(b.id || (b.ids && b.ids[0])), 'zh-Hans-CN'));
    const keyRows = toRows(keys).map(x => ({ ...x, kind: 'key', checked: !!packState[x.key] }));
    const bringRows = Array.from(brings.values()).sort((a, b) => a.tasks.length - b.tasks.length || itemName(a.ids[0]).localeCompare(itemName(b.ids[0]), 'zh-Hans-CN')).map(x => ({ ...x, kind: 'bring', checked: !!packState[x.key] }));
    const collectRows = toRows(collects).map(x => ({ ...x, kind: 'collect', checked: !!packState[x.key] }));
    return { keyRows, bringRows, collectRows };
  }
  function packTaskLinksHTML(row) {
    return (row.tasks || []).map(ref => {
      const name = (ref && ref.name) || (ref && ref.id && currentTasks()[ref.id] ? currentTasks()[ref.id].name : '');
      if (!name) return '';
      const amount = ref && Number(ref.c) > 0 ? `<em class="pack-task-qty">×${Number(ref.c)}</em>` : '';
      if (!ref || !ref.id) return `<span class="pack-linked-task is-static"><span>${esc(name)}</span>${amount}</span>`;
      return `<button type="button" class="pack-linked-task" data-open-task="${esc(ref.id)}" title="查看 ${esc(name)} 的详情和要求"><span>${esc(name)}</span>${amount}${icon('chevronRight')}</button>`;
    }).join('');
  }
  function packRowHTML(row) {
    const expanded = Array.isArray(ui.packExpandedKeys) && ui.packExpandedKeys.includes(row.key);
    const detailId = 'pack-linked-' + String(row.key).replace(/[^A-Za-z0-9_-]/g, '_');
    let iconHtml = '', name = '', meta = '';
    if (row.kind === 'key') {
      iconHtml = packIconHTML([row.id]);
      name = itemName(row.id);
      meta = '<b>钥匙</b> · ×1';
    } else if (row.kind === 'bring') {
      iconHtml = packIconHTML(row.ids);
      name = row.ids.map(itemName).join(' / ');
      meta = `<b>带入战局</b> · ×${row.c}${row.any ? ' · 任选其一' : ''}`;
    } else {
      iconHtml = packIconHTML([row.id]);
      name = itemName(row.id);
      const extra = [row.fir ? '需战局中找到' : '', ...(row.tags || [])].filter(Boolean);
      meta = `<b>带出 / 上交</b> · ×${row.c}${extra.length ? ' · ' + esc(extra.slice(0, 2).join(' · ')) : ''}`;
    }
    return `<div class="pack-row ${row.checked ? 'is-checked' : ''} ${expanded ? 'is-expanded' : ''}" data-pack-row="${esc(row.key)}">
      <label class="pack-check-wrap" title="${row.checked ? '取消已备标记' : '标记为已备'}">
        <input type="checkbox" data-pack-check="${esc(row.key)}" ${row.checked ? 'checked' : ''} aria-label="标记 ${esc(name)} 为已备">
        <span class="pack-check" aria-hidden="true">${icon('check')}</span>
      </label>
      <button type="button" class="pack-item-toggle" data-pack-item-toggle="${esc(row.key)}" aria-expanded="${expanded}" aria-controls="${detailId}" title="${expanded ? '收起对应任务' : '展开对应任务'}">
        ${iconHtml}
        <span class="pack-info"><span class="pack-name">${esc(name)}</span><span class="pack-meta">${meta}</span></span>
        <span class="pack-linked-count">${(row.tasks || []).length} 个任务${icon(expanded ? 'chevron' : 'chevronRight')}</span>
      </button>
      <div class="pack-linked-tasks" id="${detailId}" ${expanded ? '' : 'hidden'}>
        <span class="pack-linked-label">对应任务</span>
        <div class="pack-linked-list">${packTaskLinksHTML(row)}</div>
      </div>
    </div>`;
  }
  function packSectionHTML(title, iconName, rows, totalLabel, sectionKey) {
    if (!rows.length) return '';
    return `<section class="pack-section">
      <h3 class="pack-section-title"><span class="title-main">${icon(iconName)}${esc(title)} <span class="count">${totalLabel || rows.length}</span></span><button type="button" class="mini-action" data-pack-section-all="${sectionKey}">全选</button></h3>
      ${rows.map(packRowHTML).join('')}
    </section>`;
  }
  function prepCarryPanelHTML(model, mapKey, focusCount) {
    const rows = [...model.keyRows, ...model.bringRows];
    const carryChecked = rows.filter(r => r.checked).length;
    const pct = rows.length && carryChecked ? Math.max(1, Math.round((carryChecked / rows.length) * 100)) : 0;
    const empty = rows.length ? '' : `<div class="pack-empty">${icon('backpack')}本图已接取的任务没有需要带入的钥匙或物品。</div>`;
    return `<section class="pack-panel prep-carry-panel" aria-label="本趟需要带进图的钥匙和物品">
      <div class="pack-head">
        <div class="pack-head-top">
          <div>
            <p class="eyebrow">PACK FIRST</p>
            <h2>${icon('backpack')}本趟需要带进图</h2>
            <p class="pack-head-sub">${esc(mapName(mapKey))} · ${focusCount} 项可做任务 · 点击物品 / 钥匙查看对应任务</p>
          </div>
          <div class="pack-head-actions">
            <button type="button" class="icon-btn" data-copy-list title="复制任务与携行清单" aria-label="复制任务与携行清单">${icon('copy')}</button>
          </div>
        </div>
        <div class="pack-progress">
          <div class="progress-track"><span class="progress-fill" style="width:${pct}%"></span></div>
          <span>${rows.length ? `已备 ${carryChecked} / ${rows.length}` : '无需额外携带'}</span>
        </div>
      </div>
      <div class="pack-scroll prep-carry-scroll">
        ${empty}
        ${packSectionHTML('钥匙', 'key', model.keyRows, model.keyRows.length, 'keys')}
        ${packSectionHTML('带入战局', 'backpack', model.bringRows, model.bringRows.length, 'brings')}
      </div>
      <div class="pack-foot"><span class="pack-foot-note">点击物品或钥匙展开对应任务；点击任务查看详情和完整要求。左侧方框仅用于标记“已备”。</span></div>
    </section>`;
  }
  function packExtraPanelHTML(model) {
    const total = model.collectRows.length;
    if (!total) return '';
    return `<details class="pack-extra-details"${ui.packExtraOpen ? ' open' : ''}>
      <summary>${icon('box')}<span class="pack-extra-summary">其他物品 · 找到并带出 / 上交 <span class="section-count">${total}</span></span>${icon('chevron', 'chevron')}</summary>
      <section class="pack-panel pack-extra-panel">
        <div class="pack-head">
          <div class="pack-head-top">
            <div>
              <p class="eyebrow">AFTER THE RAID</p>
              <h2>${icon('box')}找到并带出 / 上交</h2>
              <p class="pack-head-sub">这些不是必须提前带进图的物品；找到后带出或上交即可。</p>
            </div>
          </div>
        </div>
        <div class="pack-scroll">
          ${packSectionHTML('找到并带出 / 上交', 'box', model.collectRows, model.collectRows.length, 'collects')}
        </div>
        <div class="pack-foot">
          <button type="button" class="secondary-btn" data-pack-all>全部勾选</button>
          <button type="button" class="secondary-btn" data-pack-clear>清空勾选</button>
          <span class="pack-foot-note">钥匙优先按当前地图筛选；未标注地图的 Wiki 条目按任务整体列出。上锁任务不进入清单。</span>
        </div>
      </section>
    </details>`;
  }

  function prepChipsForTask(t, mapKey) {
    const chips = [];
    const keys = taskKeyIdsForMap(t, mapKey);
    keys.forEach(id => {
      if (isProvidedItem(t, id)) return;
      chips.push({ kind: 'key', id, text: itemName(id), count: null });
    });
    taskBringRequirements(t, mapKey).forEach(g => {
      const names = g.ids.map(itemName).join(' / ');
      chips.push({ kind: 'bring', ids: g.ids, text: (g.any ? '任选：' : '带入：') + names, count: g.c });
    });
    (t.cols || []).forEach(c => {
      if (!c.id || isProvidedItem(t, c.id)) return;
      chips.push({ kind: 'collect', id: c.id, text: (c.fir ? '找：' : '交：') + itemName(c.id), count: c.c || 1 });
    });
    if (t.use && t.use.length) chips.push({ kind: 'use', text: `适用物品 ${t.use.length} 项`, count: null });
    return chips;
  }
  function prepCardHTML(t) {
    const st = statusOf(t.id);
    const mapKey = currentMap();
    const chips = prepChipsForTask(t, mapKey);
    const shownChips = chips.slice(0, 4);
    const more = chips.length - shownChips.length;
    const objItems = [];
    if (t.fobj || !t.obj || !t.obj.length) {
      (t.wobj || []).forEach((txt, i) => objItems.push({ text: txt, optional: false }));
    } else {
      applicableObjectives(t, mapKey).forEach(o => objItems.push({ text: (o.chapter && state.storyCurrent[state.mode][o.id] ? '【当前】' : '') + o.t, n: o.n, optional: !!o.optional }));
    }
    const locationGroups = multiLocationObjectiveGroups(t);
    const otherLocationGroups = mapKey !== 'all' && locationGroups.length
      ? locationGroups.filter(g => g.key.indexOf('map:') === 0 && g.key !== 'map:' + mapKey)
      : [];
    return `<article class="prep-card status-${st}">
      <div class="prep-card-head">
        <label class="task-check" title="${isDone(t.id) ? '取消完成标记' : '标记为已完成'}">
          <input type="checkbox" data-done-toggle="${esc(t.id)}" ${isDone(t.id) ? 'checked' : ''} aria-label="标记 ${esc(t.name)} 为已完成">
          <span class="check-visual" aria-hidden="true">${icon('check')}</span>
        </label>
        <div class="prep-card-main" role="button" tabindex="0" data-open-task="${esc(t.id)}">
          <div class="task-title-row">
            <h3 class="task-title">${esc(t.name)}</h3>
            <span class="status-pill ${st}">${statusText(st)}</span>
            ${tagsHTML(t)}
          </div>
          <div class="task-meta">
            <span class="trader-inline">${traderAvatar(t.tr)}${esc(traderName(t.tr))}</span>
            ${t.story || t.src==='wiki-feed' ? '' : `<span class="meta-item">${icon('target')}等级 ${t.lv}+</span>
            <span class="meta-item">${icon('shield')}LL${t.ll}</span>`}
            <span class="meta-item">${icon('map')}${esc(mapLabelOf(t))}</span>
          </div>
        </div>
        <div class="prep-card-actions">
          ${priorityButton(t)}
          <label class="task-defer-toggle"><input type="checkbox" data-defer-toggle="${esc(t.id)}" aria-label="暂不想做：${esc(t.name)}"><span>暂不想做</span></label>
          <button type="button" class="details-btn" data-open-task="${esc(t.id)}">详情${icon('chevronRight')}</button>
        </div>
      </div>
      <div class="prep-card-body">
        <div class="prep-obj-list">
          <div class="prep-obj-label">${icon('target')}本图可推进</div>
          ${objItems.length ? objItems.map((o, i) => `<div class="obj-line ${o.optional ? 'optional' : ''}"><span class="obj-bullet">${o.optional ? '?' : (i + 1)}</span><span>${esc(o.text)}${o.optional ? '（可选）' : ''}${o.n ? ` <span class="obj-extra">×${o.n}</span>` : ''}</span></div>`).join('') : '<div class="obj-line">当前地图没有可直接推进的目标。</div>'}
        </div>
        ${otherLocationGroups.length ? `<div class="prep-location-more">${icon('map')}<span>其他地点：</span>${otherLocationGroups.map(g => `<span class="prep-location-chip"><strong>${esc(g.label)}</strong> · ${g.objectives.length} 项</span>`).join('')}<button type="button" class="prep-location-open" data-open-task="${esc(t.id)}">按地点查看</button></div>` : ''}
        ${chips.length ? `<div class="prep-res">${shownChips.map(ch => `<span class="res-chip ${ch.kind === 'key' ? 'keys' : (ch.kind === 'bring' ? '' : 'items')}">${icon(ch.kind === 'key' ? 'key' : (ch.kind === 'bring' ? 'backpack' : (ch.kind === 'use' ? 'list' : 'box')))}${esc(ch.text)}${ch.count && ch.count > 1 ? ` ×${ch.count}` : ''}</span>`).join('')}${more > 0 ? `<span class="res-chip">+${more} 项</span>` : ''}</div>` : ''}
      </div>
    </article>`;
  }
  function offmapRowHTML(t) {
    const st = statusOf(t.id);
    return `<div class="offmap-row">
      <label class="task-check" title="标记为已完成"><input type="checkbox" data-done-toggle="${esc(t.id)}" ${isDone(t.id) ? 'checked' : ''} aria-label="标记 ${esc(t.name)} 为已完成"><span class="check-visual" aria-hidden="true">${icon('check')}</span></label>
      <div class="offmap-row-main" role="button" tabindex="0" data-open-task="${esc(t.id)}">
        <div class="offmap-row-title"><strong>${esc(t.name)}</strong><span class="status-pill ${st}">${statusText(st)}</span><span class="tag amber">战局外</span></div>
        <div class="offmap-row-note">${esc(traderName(t.tr))} · 仓库 / 商人处交付 · 不需进入战局</div>
      </div>
      <label class="task-defer-toggle"><input type="checkbox" data-defer-toggle="${esc(t.id)}" aria-label="暂不想做：${esc(t.name)}"><span>暂不想做</span></label>
      <button type="button" class="details-btn" data-open-task="${esc(t.id)}">${icon('chevronRight')}</button>
    </div>`;
  }
  function renderAllMapsPrep(container) {
    const active = acceptedTasks();
    const activeAny = active.filter(t => taskAppliesToMap(t, 'all'));
    const offmap = active.filter(t => isNonRaidTask(t));
    const cards = DATA.maps.map((m, i) => {
      const mapActive = active.filter(t => taskAppliesToMap(t, m.k));
      const ordered = mapActive.slice().sort((a, b) => a.lv - b.lv || a.name.localeCompare(b.name, 'zh-Hans-CN'));
      const top = ordered.slice(0, 3);
      const topHTML = top.length ? top.map(t => `<button type="button" class="allmap-task" data-open-task="${esc(t.id)}" title="查看任务详情">
        <span class="status-pill ${statusOf(t.id)}">${statusText(statusOf(t.id))}</span>
        <span class="allmap-task-name">${esc(t.name)}</span>
      </button>`).join('') : `<div class="allmap-none">这张图暂无已接取的任务</div>`;
      return `<article class="allmap-card ${mapActive.length ? 'has-tasks' : ''}">
        <div class="allmap-card-head">
          <div><p class="eyebrow">MAP ${String(i + 1).padStart(2, '0')}</p><h3>${esc(m.n)}</h3></div>
          <div class="allmap-stats"><strong>${mapActive.length}</strong><span>项已接取</span></div>
        </div>
        <div class="allmap-top">${topHTML}</div>
        <button type="button" class="allmap-go" data-map="${m.k}">${mapActive.length ? '准备此图' : '查看此图'} ${icon('chevronRight')}</button>
      </article>`;
    }).join('');
    const empty = !active.length ? `<div class="prep-empty allmaps-empty"><div class="prep-empty-copy"><strong>当前模式暂无已接取的任务</strong><span>确认底部的日志同步已开启，或到任务搜索里手动补录。</span></div></div>` : '';
    const offmapSection = offmap.length ? `<details class="offmap-details" open>
      <summary>${icon('box')}战局外可办（全地图） <span class="section-count">${offmap.length}</span><span class="locked-summary-sub">交付 / 改装 / 出售</span>${icon('chevron', 'chevron')}</summary>
      <div class="offmap-list">${offmap.map(offmapRowHTML).join('')}</div>
    </details>` : '';
    container.innerHTML = `
      <div class="prep-head">
        <div class="prep-head-copy">
          <p class="eyebrow">ALL MAPS · ${MODE_LABELS[state.mode]}</p>
          <div class="prep-title-line"><h1>全地图总览</h1><span class="tag green">${activeAny.length} 项可推进</span></div>
          <p class="lede">只显示已接取且仍在进行的任务。点击地图卡片进入该图的准备页，右侧会生成对应的携行清单。</p>
        </div>
        <div class="prep-kpis">
          <div class="kpi-card primary"><div class="kpi-label">${icon('target')}可推进任务</div><div class="kpi-value">${activeAny.length}<small>项</small></div><div class="kpi-sub">跨地图去重</div></div>
          <div class="kpi-card"><div class="kpi-label">${icon('pin')}已接取</div><div class="kpi-value">${active.length}<small>项</small></div><div class="kpi-sub">含战局外任务</div></div>
          <div class="kpi-card"><div class="kpi-label">${icon('map')}涉及地图</div><div class="kpi-value">${DATA.maps.filter(m => active.some(t => taskAppliesToMap(t, m.k))).length}<small>/ 13</small></div><div class="kpi-sub">点卡片可切换地图</div></div>
          <div class="kpi-card"><div class="kpi-label">${icon('box')}战局外可办</div><div class="kpi-value">${offmap.length}<small>项</small></div><div class="kpi-sub">交付 / 改装 / 出售</div></div>
        </div>
      </div>
      ${empty}
      ${priorityList(active)}
      <div class="allmaps-grid">${cards}</div>
      <div class="allmaps-foot">${offmapSection}<p class="allmaps-note">${icon('info')}全地图总览用于调度。进入具体地图后，“携行清单”会把本图需要自备的钥匙和带入物品去重汇总。</p></div>`;
  }
  function renderPrepView() {
    const container = $('#prep-content');
    if (!container) return;
    const mapKey = currentMap();
    const packContext = state.mode + '|' + mapKey;
    if (ui.packExpandedContext !== packContext) {
      ui.packExpandedContext = packContext;
      ui.packExpandedKeys = [];
      ui.packExtraOpen = false;
    }
    if (mapKey === 'all') { renderAllMapsPrep(container); return; }
    const activeTasks = acceptedTasks();
    const focus = activeTasks.filter(t => taskAppliesToMap(t, mapKey));
    const offmap = activeTasks.filter(t => isNonRaidTask(t));
    const packModel = buildPackModel(focus, mapKey);
    const carryRows = [...packModel.keyRows, ...packModel.bringRows];
    const carryPending = carryRows.length - carryRows.filter(r => r.checked).length;
    const trackedSection = focus.length ? `<section class="prep-section">
      <div class="prep-section-head"><h2>${icon('pin')}本图已接取 <span class="section-count">${focus.length}</span></h2></div>
      <div class="prep-list">${focus.map(prepCardHTML).join('')}</div>
    </section>` : `<div class="prep-empty"><div class="prep-empty-copy"><strong>${esc(mapName(mapKey))}暂无已接取的战局内任务</strong><span>可切换地图、同步游戏日志，或到任务搜索查看任务详情。</span></div><button class="secondary-btn" type="button" data-tab="quests">任务搜索</button></div>`;
    const offmapSection = offmap.length ? `<details class="offmap-details">
      <summary>${icon('box')}战局外可办 <span class="section-count">${offmap.length}</span><span class="locked-summary-sub">交付 / 改装 / 出售</span>${icon('chevron', 'chevron')}</summary>
      <div class="offmap-list">${offmap.map(offmapRowHTML).join('')}</div>
    </details>` : '';
    container.innerHTML = `
      <div class="prep-head">
        <div class="prep-head-copy">
          <p class="eyebrow">RAID BRIEFING · ${MODE_LABELS[state.mode]}</p>
          <div class="prep-title-line"><h1>${esc(mapName(mapKey))}</h1><span class="tag amber">${focus.length} 项已接取</span></div>
          <p class="lede">先看本趟需要带进图的钥匙和物品，再看下面这趟可以做的任务。点物品或钥匙可展开对应任务，点任务可查看详情和要求。</p>
        </div>
        <div class="prep-kpis">
          <div class="kpi-card primary"><div class="kpi-label">${icon('target')}本图已接取</div><div class="kpi-value">${focus.length}<small>项</small></div><div class="kpi-sub">战局内任务</div></div>
          <div class="kpi-card"><div class="kpi-label">${icon('box')}战局外可办</div><div class="kpi-value">${offmap.length}<small>项</small></div><div class="kpi-sub">已接取的交付等任务</div></div>
          <div class="kpi-card"><div class="kpi-label">${icon('key')}需要钥匙</div><div class="kpi-value">${packModel.keyRows.length}<small>把</small></div><div class="kpi-sub">去重后按本图筛选</div></div>
          <div class="kpi-card"><div class="kpi-label">${icon('backpack')}待带进图</div><div class="kpi-value">${carryPending}<small>/ ${carryRows.length}</small></div><div class="kpi-sub">${carryRows.length ? '钥匙与带入物品' : '暂无额外携带'}</div></div>
        </div>
      </div>
      <div class="prep-layout raid-prep-layout">
        ${priorityList(focus)}
        ${prepCarryPanelHTML(packModel, mapKey, focus.length)}
        <div class="prep-tasks">
          ${trackedSection}
          ${offmapSection}
        </div>
        ${packExtraPanelHTML(packModel)}
      </div>`;
  }
  function getFocusTasks(mapKey = currentMap()) {
    return acceptedTasks().filter(t => taskAppliesToMap(t, mapKey));
  }
  function updatePackUIOnly() {
    if (state.tab !== 'prep') return;
    const oldScroll = $('.pack-scroll')?.scrollTop || 0;
    const oldWindowScroll = window.scrollY;
    renderPrepView();
    const sc = $('.pack-scroll'); if (sc) sc.scrollTop = oldScroll;
    window.scrollTo(0, oldWindowScroll);
  }
  function togglePackItem(packKey) {
    if (!packKey) return;
    const wasExpanded = Array.isArray(ui.packExpandedKeys) && ui.packExpandedKeys.includes(packKey);
    // Accordion: opening one carry item/key closes any other open association list.
    ui.packExpandedKeys = wasExpanded ? [] : [packKey];
    updatePackUIOnly();
  }
  function copyPackList() {
    const mapKey = currentMap();
    const focus = getFocusTasks(mapKey);
    const model = buildPackModel(focus, mapKey);
    const lines = [`【${mapName(mapKey)} · 下图清单】${MODE_LABELS[state.mode]}`, ''];
    if (model.keyRows.length) {
      lines.push(`钥匙（${model.keyRows.length}）`);
      model.keyRows.forEach(r => lines.push(`${r.checked ? '☑' : '☐'} ${itemName(r.id)}  — ${r.tasks.map(x => x.name).join('、')}`));
      lines.push('');
    }
    if (model.bringRows.length) {
      lines.push(`带入战局（${model.bringRows.length}）`);
      model.bringRows.forEach(r => lines.push(`${r.checked ? '☑' : '☐'} ${r.ids.map(itemName).join(' / ')} ×${r.c}${r.any ? '（任选其一）' : ''}  — ${r.tasks.map(x => x.name).join('、')}`));
      lines.push('');
    }
    if (!model.keyRows.length && !model.bringRows.length) lines.push('本图没有必须提前带进图的钥匙或物品。', '');
    lines.push(`本趟可做任务（${focus.length}）`);
    focus.forEach(t => lines.push(`● 已接取  ${t.name}（${traderName(t.tr)}）`));
    const text = lines.join('\n');
    copyText(text).then(ok => {
      if (ok) showToast('已复制任务与携行清单', { type: 'success' });
      else showToast('复制失败，请检查浏览器剪贴板权限', { type: 'danger' });
    });
  }
  async function copyText(text) {
    try {
      if (navigator.clipboard && window.isSecureContext) { await navigator.clipboard.writeText(text); return true; }
    } catch (err) { /* fall through */ }
    try {
      const ta = document.createElement('textarea');
      ta.value = text; ta.style.position = 'fixed'; ta.style.top = '-1000px'; ta.style.left = '-1000px';
      document.body.appendChild(ta); ta.focus(); ta.select();
      const ok = document.execCommand('copy');
      ta.remove(); return ok;
    } catch (err) { return false; }
  }

  /* ------------------------------------------------------------------------
     Desktop overlay helper integration (optional, only when served by the helper)
     ------------------------------------------------------------------------ */
  function helperAvailable() {
    return !!(ui.helper && ui.helper.helper);
  }
  function hotkeyTextFor(action) {
    const binding = HOTKEY_BINDINGS[action] || HOTKEY_BINDINGS.lock;
    return (ui.helper && ui.helper[binding.textKey]) || binding.defaultText;
  }
  function helperHotkeyText() {
    return hotkeyTextFor('lock');
  }
  async function openWikiInBrowser(url) {
    if (!url) return;
    if (!helperAvailable()) {
      window.open(url, '_blank', 'noopener,noreferrer');
      return;
    }
    try {
      const res = await fetch('/api/open-url', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ url: url }) });
      const data = await res.json().catch(() => ({}));
      if (res.ok && data && data.ok) return;
      showToast((data && data.error) || '打开 Wiki 页面失败。', { type: 'danger', duration: 6000 });
    } catch (err) {
      showToast('打开 Wiki 页面失败：' + err.message, { type: 'danger', duration: 6000 });
    }
  }
  function setBgOpacityControlValue(transparency) {
    const value = Math.max(0, Math.min(80, Math.round(Number(transparency) || 0)));
    ui.bgOpacityValue = value;
    document.querySelectorAll('[data-bg-opacity-range]').forEach(el => {
      if (Number(el.value) !== value) el.value = String(value);
    });
    document.querySelectorAll('[data-bg-opacity-value]').forEach(el => { el.textContent = value + '%'; });
  }
  function syncBackgroundOpacityControls() {
    if (!ui.helper) return;
    if (ui.bgOpacityPending || ui.bgOpacityTimer) return;
    const opacity = Number(ui.helper.windowOpacity);
    if (!Number.isFinite(opacity)) return;
    setBgOpacityControlValue(100 - opacity);
  }
  function persistBackgroundTransparency(transparency) {
    if (!ui.helper) return;
    const seq = ++ui.bgOpacityApplySeq;
    ui.bgOpacityPending = true;
    const opacity = Math.max(20, Math.min(100, 100 - transparency));
    fetch('/api/window-opacity', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ opacity: opacity })
    }).then(r => r.json()).then(data => {
      if (!data || !data.ok) throw new Error(data && data.error || '设置失败');
      if (seq !== ui.bgOpacityApplySeq) return;
      if (data.windowOpacity !== undefined) ui.helper.windowOpacity = Number(data.windowOpacity);
      if (data.windowOpacityActive !== undefined) ui.helper.windowOpacityActive = !!data.windowOpacityActive;
      ui.bgOpacityPending = false;
      syncBackgroundOpacityControls();
    }).catch(err => {
      if (seq !== ui.bgOpacityApplySeq) return;
      ui.bgOpacityPending = false;
      showToast('背景透明度设置失败：' + (err && err.message ? err.message : err), { type: 'danger' });
    });
  }
  function setBackgroundOpacityFromSlider(value) {
    const transparency = Math.max(0, Math.min(80, Math.round(Number(value) || 0)));
    ui.bgOpacityPending = true;
    setBgOpacityControlValue(transparency);
    clearTimeout(ui.bgOpacityTimer);
    ui.bgOpacityTimer = setTimeout(function () { ui.bgOpacityTimer = null; persistBackgroundTransparency(transparency); }, 70);
  }
  function cancelBgOpacityDockClose() {
    if (ui.bgOpacityDockTimer) {
      clearTimeout(ui.bgOpacityDockTimer);
      ui.bgOpacityDockTimer = null;
    }
  }
  function setBgOpacityDockOpen(open) {
    open = !!open;
    ui.bgOpacityDockOpen = open;
    const panel = $('#bg-opacity-panel');
    const arrow = $('#bg-opacity-arrow');
    if (panel) panel.hidden = !open;
    if (arrow) {
      arrow.setAttribute('aria-expanded', String(open));
      const label = open ? '收起背景透明度控制' : '展开背景透明度控制';
      arrow.setAttribute('title', label);
      arrow.setAttribute('aria-label', label);
    }
    cancelBgOpacityDockClose();
    if (open) syncBackgroundOpacityControls();
  }
  function scheduleBgOpacityDockClose() {
    if (!ui.bgOpacityDockOpen) return;
    cancelBgOpacityDockClose();
    ui.bgOpacityDockTimer = setTimeout(function () {
      ui.bgOpacityDockTimer = null;
      setBgOpacityDockOpen(false);
    }, FOCUS_LIST_AUTO_COLLAPSE_MS);
  }
  function syncFocusWindowOpacity() {
    if (!ui.helper) return;
    const active = !!ui.raidFocus;
    if (!!ui.helper.windowOpacityActive === active && !(active && ui.focusFrameDirty)) return;
    if (ui.focusOpacitySyncPending === active) return;
    ui.focusOpacitySyncPending = active;
    ui.focusFrameDirty = false;
    const horizontalFrame = Math.max(0, window.outerWidth - window.innerWidth);
    const titlebarHeight = Math.max(0, window.outerHeight - window.innerHeight - horizontalFrame / 2);
    const clipTop = Math.round(titlebarHeight * (window.devicePixelRatio || 1));
    fetch('/api/window-opacity', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ active: active, clipTop: clipTop })
    }).then(r => r.json()).then(data => {
      if (!data || !data.ok || !ui.helper) return;
      ui.helper.windowOpacityActive = !!data.windowOpacityActive;
      if (data.windowOpacity !== undefined) ui.helper.windowOpacity = Number(data.windowOpacity);
    }).catch(() => { }).finally(() => {
      if (ui.focusOpacitySyncPending === active) ui.focusOpacitySyncPending = null;
    });
  }
  function syncPureMapWindow() {
    if (!helperAvailable()) return;
    const desired = !!(ui.raidFocus && ui.raidMapOnly);
    if (ui.pureMapSyncBusy) { ui.pureMapSyncWanted = desired; return; }
    if (!!ui.helper.pureMapMode === desired) return;
    ui.pureMapSyncBusy = true; ui.pureMapSyncWanted = desired;
    fetch('/api/window-pure-map', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ active: desired })
    }).then(r => r.json()).then(data => {
      if (!data || !data.ok || !ui.helper) return;
      ui.helper.pureMapMode = !!data.pureMapMode;
      if (data.windowOpacity !== undefined) ui.helper.windowOpacity = Number(data.windowOpacity);
      if (data.windowOpacityActive !== undefined) ui.helper.windowOpacityActive = !!data.windowOpacityActive;
    }).catch(() => { }).finally(() => {
      ui.pureMapSyncBusy = false;
      if (ui.pureMapSyncWanted !== desired) syncPureMapWindow();
    });
  }
  function autoCleanIntervalLabel(seconds) {
    const value = Number(seconds) || 3600;
    return ({ 3600: '每 1 小时', 21600: '每 6 小时', 86400: '每 1 天', 259200: '每 3 天' })[value] || '每 1 小时';
  }
  function updateHelperUI() {
    if(ui.helper?.display){
      document.documentElement.style.setProperty('--focus-scale-x',String(ui.helper.display.scale||1));
      document.querySelector('[data-display-card]')?.refreshStatus?.(ui.helper.display);
    }
    refreshStoryCapture();
    const closeSelect = $('[data-close-mode]');
    if (closeSelect && !closeSelect.disabled && document.activeElement !== closeSelect && ui.helper?.closeMode &&
        closeSelect.value !== ui.helper.closeMode) closeSelect.value = ui.helper.closeMode;
    syncBackgroundOpacityControls();
    syncFocusWindowOpacity();
    const wrap = $('#helper-controls');
    if (!wrap || !ui.helper) return;
    wrap.hidden = false;
    const locked = !!ui.helper.locked;
    const hotkeyOk = ui.helper.hotkeyOk !== false;
    wrap.classList.toggle('is-locked', locked);
    const shotClearBtn = $('#helper-shot-clear-btn');
    if (shotClearBtn) {
      const shotBusy = !!ui.screenshotBusy;
      const shotTotal = Math.max(0, Number(ui.helper.screenshotTotal) || 0);
      const shotBytes = Math.max(0, Number(ui.helper.screenshotBytes) || 0);
      shotClearBtn.disabled = shotBusy || shotTotal <= 0;
      shotClearBtn.setAttribute('aria-busy', String(shotBusy));
      shotClearBtn.innerHTML = `${icon('trash')}<span>${shotBusy ? '处理中…' : '清空截图'}</span>`;
      shotClearBtn.title = shotTotal > 0
          ? `永久删除游戏截图目录里的全部 ${shotTotal} 张截图（约 ${formatByteSize(shotBytes)}），并清空旧截图记录；不会影响任务进度`
          : '截图目录里没有可清空的截图';
    }
    const autoCleanSel = $('#helper-auto-clean-select');
    if (autoCleanSel && document.activeElement !== autoCleanSel) {
      const autoCleanOn = !!ui.helper.autoCleanScreenshots;
      const autoCleanSeconds = Number(ui.helper.autoCleanIntervalSeconds) || 3600;
      autoCleanSel.value = autoCleanOn ? String(autoCleanSeconds) : '0';
    }
    if (autoCleanSel) {
      const autoCleanOn = !!ui.helper.autoCleanScreenshots;
      const autoCleanSeconds = Number(ui.helper.autoCleanIntervalSeconds) || 3600;
      const autoCleanWrap = autoCleanSel.closest('.helper-autoclean');
      if (autoCleanWrap) autoCleanWrap.classList.toggle('is-on', autoCleanOn);
      const nextSec = Number(ui.helper.autoCleanNextRunUtc) || 0;
      const nextText = nextSec > 0 ? new Date(nextSec * 1000).toLocaleString('zh-CN', { hour12: false }) : '';
      const lastText = ui.helper.autoCleanLastSummary || '';
      const autoCleanTitle = autoCleanOn
        ? '已开启：' + autoCleanIntervalLabel(autoCleanSeconds) + '自动清空一次截图目录' + (nextText ? '；下次计划：' + nextText : '') + (lastText ? '；上次：' + lastText : '')
        : '定时自动清空游戏截图目录（当前关闭）。选择周期后会开启，可在同一处选择“关闭”停止。';
      if (autoCleanWrap) autoCleanWrap.title = autoCleanTitle;
      autoCleanSel.title = autoCleanTitle;
    }
    const lockBtn = $('#helper-lock-btn');
    if (lockBtn) {
      const hkText = helperHotkeyText();
      lockBtn.disabled = !hotkeyOk;
      if (!hotkeyOk) {
        lockBtn.innerHTML = `${icon('lock')}<span>热键冲突</span>`;
    lockBtn.title = hkText + ' 已被其他程序占用。为避免锁住后无法解锁，锁定按钮已禁用；可在设置里更换快捷键，或用托盘菜单手动锁定/解锁。';
      } else {
        lockBtn.innerHTML = `${icon('lock')}<span>${locked ? '已锁定' : '锁定鼠标'}</span>`;
        lockBtn.setAttribute('aria-pressed', String(locked));
        lockBtn.title = locked ? '窗口已置顶，已开启鼠标穿透；按 ' + hkText + ' 解锁' : '专注模式始终置顶，锁定后鼠标穿透，按 ' + hkText + ' 解锁';
      }
    }
    const syncBtn = $('#helper-sync-btn');
    if (syncBtn) {
      const readLogs = !!ui.helper.readLogs;
      const found = !!ui.helper.logPath && ui.helper.logPathValid !== false;
      syncBtn.innerHTML = `${icon('refresh')}<span>${readLogs ? (found ? '日志同步：开' : '日志同步：路径有问题') : '日志同步：关'}</span>`;
      syncBtn.setAttribute('aria-pressed', String(readLogs));
      syncBtn.title = ui.helper.logPathProblem || ui.helper.logError || (found ? `读取：${ui.helper.logPath}` : '没有找到可用的 EFT 日志目录，可在设置里识别或更改路径');
    }
    const manualSyncBtn = $('#helper-sync-now-btn');
    if (manualSyncBtn) {
      const syncing = !!ui.helperManualSyncing;
      manualSyncBtn.disabled = syncing;
      manualSyncBtn.setAttribute('aria-busy', String(syncing));
      manualSyncBtn.innerHTML = `${icon('refresh')}<span>${syncing ? '同步中…' : '手动同步'}</span>`;
      manualSyncBtn.title = '立即强制重新读取本地游戏日志并同步当前进度；自动同步关闭时也可用';
    }
    const dot = $('#helper-dot');
    if (dot) dot.title = `桌面悬浮窗助手已连接${ui.helper.logError ? ' · ' + ui.helper.logError : ''}`;
  }
  function pathHealthIssues(helper = ui.helper) {
    const issues = [];
    if (!helper) return issues;
    if (!helper.screenshotDir || helper.screenshotDirExists === false) {
      issues.push({ kind: 'screenshot', label: '游戏截图目录', message: helper.screenshotDirProblem || (helper.screenshotDir ? '目录不可用' : '尚未识别到游戏截图目录') });
    }
    if (!helper.logPath || helper.logPathValid === false) {
      issues.push({ kind: 'log', label: '游戏日志目录', message: helper.logPathProblem || (helper.logPath ? '目录不可用' : '尚未识别到游戏日志目录') });
    }
    return issues;
  }
  function updatePathHealthUI() {
    const banner = $('#path-health-banner');
    if (!banner) return;
    const issues = pathHealthIssues();
    const show = issues.length > 0 && !ui.raidFocus;
    const key = show ? issues.map(item => item.kind + ':' + item.message).join('|') : '';
    if (ui.pathHealthRenderKey === key) return;
    ui.pathHealthRenderKey = key;
    if (!show) { banner.hidden = true; banner.innerHTML = ''; return; }
    banner.hidden = false;
    banner.innerHTML = `${icon('alert')}<span class="path-health-copy"><strong>路径检查：</strong>${esc(issues.map(item => item.label + ' · ' + item.message).join('；'))}</span><button type="button" class="ghost-btn path-health-action" data-open-path-check>立即处理</button>`;
  }
  function openPathCheckModal() {
    ui.lastFocus = document.activeElement;
    ui.modal = 'pathCheck';
    renderModal();
    const first = $('.path-check-modal .modal-close, .path-check-modal [data-path-recheck]');
    if (first) first.focus({ preventScroll: true });
  }
  function maybePromptStartupPathCheck() {
    if (ui.pathCheckPrompted || !helperAvailable()) return;
    if (ui.raidFocus) return;
    if (!pathHealthIssues().length) return;
    ui.pathCheckPrompted = true;
    openPathCheckModal();
  }
  function renderPathCheckModal(root) {
    const issues = pathHealthIssues();
    const count = issues.length;
    root.innerHTML = `<div class="modal-backdrop">
      <div class="modal-card path-check-modal" role="dialog" aria-modal="true" aria-labelledby="path-check-title">
        <div class="modal-head">
          <div>
            <p class="eyebrow">STARTUP PATH CHECK</p>
            <h2 id="path-check-title">启动路径检查</h2>
            <p>${count ? '发现 ' + count + ' 项路径需要处理；修正并检查通过后即可正常使用。' : '游戏截图目录和游戏日志目录都已识别通过，可以正常使用。'}</p>
          </div>
          <button type="button" class="modal-close" data-close-modal aria-label="关闭路径检查">${icon('x')}</button>
        </div>
        <div class="modal-body path-check-body">
          <div class="modal-note path-check-note${count ? ' is-warning' : ''}">${icon(count ? 'alert' : 'check')}<span>${count ? '可以点下面的“自动识别路径”重新扫描；仍找不到时，点“更改路径”手动选择。每改一次都会重新检查，两项都有效后窗口会自动关闭。' : '两个路径都有效，可以正常使用。关闭本窗口后仍可到“设置”里随时更改。'}</span></div>
          ${renderPathSettingsHtml('screenshot')}
          ${renderPathSettingsHtml('log')}
        </div>
        <div class="modal-foot">
          <button type="button" class="secondary-btn" data-path-recheck>重新检查</button>
          <button type="button" class="primary-btn" data-close-modal>${count ? '先进入工具' : '进入工具'}</button>
        </div>
      </div>
    </div>`;
    document.body.classList.add('modal-open');
  }
  const bsgStates = {
    0: ['online', '在线', '官方总体状态正常'],
    1: ['offline', '离线', '官方正在更新维护'],
    2: ['partial', '部分异常', '部分服务出现问题'],
    3: ['offline', '离线', '官方报告服务器停机'],
    '-2': ['pending', '查询中', '正在查询 BSG 官方状态']
  };
  let bsgTimeout;
  function showBsgStatus(snapshot) {
    const el = $('#bsg-status');
    if (!el) return;
    const [state, label, hint] = bsgStates[snapshot?.code] || ['unknown','未知','暂时无法获取官方状态'];
    el.dataset.state = state;
    const value = el.querySelector('strong');
    if (value.textContent !== label) value.textContent = label;
    el.title = 'BSG · ' + hint + (snapshot?.time && state !== 'pending' ? ' · 最近查询 ' + snapshot.time : '');
    clearTimeout(bsgTimeout);
    if (snapshot) bsgTimeout = setTimeout(() => showBsgStatus(null), 15000);
  }

  async function refreshHelperStatus() {
    if (!helperAvailable()) return;
    try {
      const res = await fetch('/api/status', { cache: 'no-store' });
      if (!res.ok) return;
      const st = await res.json();
      if (st && st.helper) { ui.helper = st; showBsgStatus(st.bsgStatus); consumeHelperMapOnlyHotkey(st.mapOnlyHotkeySequence); updateHelperUI(); syncPureMapWindow(); handleLiveMapStatus(st.liveMap); updatePathHealthUI(); }
    } catch (err) { /* helper temporarily unavailable */ }
  }
  function normalizeSearchText(value) {
    return String(value || '').toLowerCase().replace(/[\s\u00a0\-–—_.·:：,，。、!！?？"'“”‘’()（）\[\]【】<>《》/\\|+]/g, '');
  }
  function detectActiveTaskFromScreenshot(screen) {
    if (!screen || screen.kind !== 'task') return null;
    const raw = normalizeSearchText(screen.rawText);
    const marker = raw.indexOf('进行中');
    if (marker < 0) return null;
    const tasks = currentTasks();
    let best = null;
    for (const id of Object.keys(tasks)) {
      const title = normalizeSearchText(tasks[id] && tasks[id].name);
      if (title.length < 2) continue;
      let idx = raw.indexOf(title);
      let nearest = -1;
      while (idx !== -1) {
        if (idx < marker) nearest = idx;
        idx = raw.indexOf(title, idx + 1);
      }
      if (nearest < 0) continue;
      const distance = marker - nearest;
      if (!best || distance < best.distance) best = { id: id, name: tasks[id].name, distance: distance };
    }
    return best;
  }
  function matchTaskRow(text) {
    const raw = normalizeSearchText(text);
    if (!raw) return null;
    const rawNoYi = raw.replace(/一/g, '');
    const tasks = currentTasks();
    let best = null;
    for (const id of Object.keys(tasks)) {
      const task = tasks[id];
      if (!task) continue;
      for (const displayName of [task.name, task.en]) {
        const name = normalizeSearchText(displayName);
        if (!name || name.length < 2) continue;
        let score = -1;
        let at = raw.indexOf(name);
        if (at >= 0) {
          score = 10000 + name.length * 1000 - Math.min(at, 500);
        } else {
          const noYi = name.replace(/一/g, '');
          if (!noYi) continue;
          at = rawNoYi.indexOf(noYi);
          if (at >= 0) score = 5000 + noYi.length * 900 - Math.min(at, 500);
        }
        if (score > 0 && (!best || score > best.score)) best = { id: id, name: task.name, score: score };
      }
    }
    return best ? { id: best.id, name: best.name } : null;
  }
  async function helperStartScreenshots() {
    if (!helperAvailable() || ui.screenshotBusy) return;
    try {
      const res = await fetch('/api/screenshot/start', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: '{}' });
      const data = await res.json().catch(() => ({}));
      if (!res.ok || !data || !data.ok) {
        showToast('开始截图失败：' + ((data && data.error) || '悬浮窗助手没有返回结果'), { type: 'danger', duration: 6500 });
        return;
      }
      if (ui.helper) {
        ui.helper.screenshotActive = true;
        ui.helper.screenshotCount = 0;
        ui.helper.screenshotDir = data.dir || ui.helper.screenshotDir || '';
      }
      updateHelperUI();
      showToast('已开始监听新截图。请在游戏内用游戏设置的截图按键截图，截完后点“停止截图”。', { duration: 6500 });
    } catch (err) {
      showToast('开始截图失败：' + err.message, { type: 'danger', duration: 6500 });
    }
  }
  function handleScreenshotResults(data) {
    const screens = Array.isArray(data && data.screens) ? data.screens : [];
    if (!screens.length) {
      showToast('没有识别到截图内容。', { type: 'danger', duration: 6500 });
      return;
    }
    const overviews = screens.filter(s => s && s.kind === 'overview');
    const merchants = screens.filter(s => s && s.kind === 'merchant');
    const taskScreens = screens.filter(s => s && s.kind === 'task');
    let level = null;
    let faction = null;
    overviews.forEach(s => {
      const lv = Number(s.level);
      if (Number.isFinite(lv) && lv > 0) level = clamp(Math.round(lv), 1, 99);
      if (s.faction === 'USEC' || s.faction === 'BEAR') faction = s.faction;
    });
    const taskUpdates = new Map();
    taskScreens.forEach(s => {
      const screenUpdates = new Map();
      const rows = Array.isArray(s && s.taskRows) ? s.taskRows : [];
      rows.forEach(row => {
        if (!row) return;
        const status = row.status === 'completed' ? 'done' : (row.status === 'in_progress' ? 'in_progress' : '');
        if (!status) return;
        const matched = matchTaskRow(row.text);
        if (!matched) return;
        screenUpdates.set(matched.id, { id: matched.id, name: matched.name, status: status });
      });
      // Older helper builds only supplied the selected "进行中" header. Keep that
      // fallback while preferring the explicit orange/blue list rows above.
      const found = detectActiveTaskFromScreenshot(s);
      if (found && !screenUpdates.has(found.id)) {
        screenUpdates.set(found.id, { id: found.id, name: found.name, status: 'in_progress' });
      }
      screenUpdates.forEach((u, id) => taskUpdates.set(id, u));
    });
    const taskActions = [];
    let recognizedDone = 0;
    let recognizedActive = 0;
    let recognizedSkippedDone = 0;
    taskUpdates.forEach(u => {
      const done = !!state.done[state.mode][u.id];
      const tracked = !!state.tracked[state.mode][u.id];
      const failed = !!state.failed[state.mode][u.id];
      // A screenshot can be older than a completion that has already arrived
      // from the game logs. Never downgrade a completed task to in-progress.
      if (u.status === 'in_progress' && done) { recognizedSkippedDone++; return; }
      if (u.status === 'done') recognizedDone++; else recognizedActive++;
      if (u.status === 'done') {
        if (!done || tracked || failed) taskActions.push(u);
      } else if (!tracked || failed) {
        taskActions.push(u);
      }
    });
    const llUpdates = {};
    const llFailures = [];
    screens.forEach(s => {
      if (!s) return;
      if (Array.isArray(s.traderLevels)) {
        s.traderLevels.forEach(t => {
          if (!t || !TRADER_BY_ID[t.id]) return;
          const v = Number(t.level);
          if (Number.isFinite(v)) llUpdates[t.id] = clamp(Math.round(v), 1, 4);
        });
      }
      if (s.llNote) llFailures.push(s.llNote);
    });
    const llCount = Object.keys(llUpdates).length;
    const llAttempted = taskScreens.length > 0 || merchants.length > 0;
    const parts = [];
    if (level != null) parts.push('等级 ' + level);
    if (faction) parts.push('阵营 ' + faction);
    if (llCount) parts.push('商人等级已读取 ' + llCount + ' 个');
    else if (llAttempted) parts.push('未识别到商人等级（LL 不变）');
    if (recognizedDone) parts.push('已完成任务 ' + recognizedDone + ' 个');
    if (recognizedActive) parts.push('进行中任务 ' + recognizedActive + ' 个');
    if (recognizedSkippedDone) parts.push(recognizedSkippedDone + ' 个橙色任务已标记为完成，保留已完成');
    if (!overviews.length && !recognizedDone && !recognizedActive && !llCount) {
      const msg = llFailures.length
        ? '识别到了任务或商人页，但商人等级没有读全。' + (llFailures[0] || '') + ' 请使用完整 16:9 全屏商人页或任务页截图。'
        : '识别了 ' + screens.length + ' 张截图，但没有识别到角色等级、商人等级或任务列表状态。请至少截取一张角色总览页或任务页。';
      showToast(msg, { type: 'danger', duration: 8000 });
      return;
    }
    let raw = '';
    screens.forEach(s => {
      const label = ({ overview: '角色总览', merchant: '商人页', task: '任务页', other: '其他页面' })[s.kind] || '其他页面';
      raw += '【' + (s.name || '截图') + ' · ' + label + '】\n' + String(s.rawText || s.error || '').slice(0, 5000) + '\n\n';
      if (s.llNote) raw += '【商人等级识别】' + s.llNote + '\n\n';
      if (Array.isArray(s.taskRows) && s.taskRows.length) {
        raw += '【任务列表识别】\n' + s.taskRows.map(r => {
          const st = ({ completed: '已完成', in_progress: '进行中', selected: '选中(未采用)' })[r.status] || r.status;
          return st + '：' + r.text;
        }).join('\n') + '\n\n';
      }
      if (s.taskListNote) raw += '【任务列表识别】' + s.taskListNote + '\n\n';
    });
    openProfileModal({
      level: level != null ? level : null,
      faction: faction,
      ll: llUpdates,
      notice: parts.join(' · '),
      rawText: raw.slice(0, 22000),
      shotCount: screens.length,
      taskActions: taskActions
    });
    showToast('截图识别完成，请确认识别结果后保存。', { duration: 5200 });
  }
  async function helperStopScreenshots() {
    if (!helperAvailable() || ui.screenshotBusy) return;
    const planned = Number(ui.helper.screenshotCount) || 0;
    ui.screenshotBusy = true;
    updateHelperUI();
    showToast(planned > 0 ? '正在识别 ' + planned + ' 张新截图，请稍候…' : '正在停止截图并检查新截图…', { duration: 9000 });
    let timedOut = false;
    const controller = typeof AbortController !== 'undefined' ? new AbortController() : null;
    const abortTimer = controller ? setTimeout(() => { timedOut = true; controller.abort(); }, 240000) : null;
    try {
      const res = await fetch('/api/screenshot/stop', {
        method: 'POST', headers: { 'Content-Type': 'application/json' }, body: '{}',
        signal: controller ? controller.signal : undefined
      });
      const data = await res.json().catch(() => ({}));
      if (!res.ok || !data || !data.ok) {
        showToast('识别失败：' + ((data && data.error) || '悬浮窗助手没有返回结果'), { type: 'danger', duration: 8000 });
        return;
      }
      if (ui.helper) {
        ui.helper.screenshotActive = false;
        ui.helper.screenshotCount = 0;
      }
      handleScreenshotResults(data);
    } catch (err) {
      showToast(timedOut ? '识别超时。截图较多时可能需要更久，请稍后重试。' : '识别失败：' + err.message, { type: 'danger', duration: 8000 });
    } finally {
      if (abortTimer) clearTimeout(abortTimer);
      ui.screenshotBusy = false;
      updateHelperUI();
      refreshHelperStatus();
    }
  }
  async function helperRereadRequest(endpoint, payload, startMessage, actionLabel) {
    if (!helperAvailable() || ui.screenshotBusy) return;
    if (ui.helper && ui.helper.screenshotActive) { showToast('请先点“停止截图”，再重新识别。', { type: 'danger', duration: 5200 }); return; }
    ui.screenshotBusy = true;
    updateHelperUI();
    showToast(startMessage, { duration: 9000 });
    let timedOut = false;
    const controller = typeof AbortController !== 'undefined' ? new AbortController() : null;
    const abortTimer = controller ? setTimeout(() => { timedOut = true; controller.abort(); }, 240000) : null;
    try {
      const res = await fetch(endpoint, {
        method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload || {}),
        signal: controller ? controller.signal : undefined
      });
      const data = await res.json().catch(() => ({}));
      if (!res.ok || !data || !data.ok) {
        showToast(actionLabel + '失败：' + ((data && data.error) || '悬浮窗助手没有返回结果'), { type: 'danger', duration: 8000 });
        return;
      }
      if (data.note) showToast(data.note, { type: 'danger', duration: 8000 });
      handleScreenshotResults(data);
    } catch (err) {
      showToast(timedOut ? actionLabel + '超时。截图较多时可能需要更久，请稍后重试。' : actionLabel + '失败：' + err.message, { type: 'danger', duration: 8000 });
    } finally {
      if (abortTimer) clearTimeout(abortTimer);
      ui.screenshotBusy = false;
      updateHelperUI();
      refreshHelperStatus();
    }
  }
  async function helperRereadScreenshots() {
    return helperRereadRequest('/api/screenshot/reread', {}, '正在重新识别截图目录里最近的 20 张截图，请稍候…', '重新识别');
  }
  async function helperOpenShotBatches() {
    if (!helperAvailable() || ui.screenshotBusy) return;
    if (ui.helper && ui.helper.screenshotActive) { showToast('请先点“停止截图”，再重读截图批次。', { type: 'danger', duration: 5200 }); return; }
    await refreshHelperStatus();
    const shotBatches = Array.isArray(ui.helper && ui.helper.shotBatches) ? ui.helper.shotBatches : [];
    if (!shotBatches.length) { showToast('还没有保留的截图批次。先点“开始截图/停止截图”完成一批。', { type: 'danger', duration: 6500 }); return; }
    ui.lastFocus = document.activeElement;
    ui.profilePrefill = null;
    ui.modal = 'shotBatches';
    renderModal();
    const first = $('.modal-card .modal-close'); if (first) first.focus({ preventScroll: true });
  }
  async function helperRereadBatch(id) {
    const shotBatches = Array.isArray(ui.helper && ui.helper.shotBatches) ? ui.helper.shotBatches : [];
    const batch = shotBatches.find(b => b && String(b.id) === String(id));
    if (!batch) { showToast('这个截图批次已经不存在了。', { type: 'danger', duration: 6000 }); return; }
    const count = Math.max(0, Number(batch.count) || 0);
    closeModal();
    return helperRereadRequest('/api/screenshot/reread-batch', { id: batch.id }, '正在重读 ' + count + ' 张截图（' + (batch.at || '上一批') + '），请稍候…', '重读批次');
  }
  async function helperClearScreenshots() {
    if (!helperAvailable() || ui.screenshotBusy) return;
    if (ui.helper && ui.helper.screenshotActive) { showToast('请先点“停止截图”，再清空截图。', { type: 'danger', duration: 5200 }); return; }
    await refreshHelperStatus();
    if (ui.helper && ui.helper.screenshotActive) { showToast('请先点“停止截图”，再清空截图。', { type: 'danger', duration: 5200 }); return; }
    const total = Math.max(0, Number(ui.helper && ui.helper.screenshotTotal) || 0);
    const totalBytes = Math.max(0, Number(ui.helper && ui.helper.screenshotBytes) || 0);
    if (total <= 0) { showToast('游戏截图目录里没有可清空的截图。', { duration: 5000 }); return; }
    const dir = (ui.helper && ui.helper.screenshotDir) || '';
    const message = `将永久删除游戏截图目录里的全部 ${total} 张截图（约 ${formatByteSize(totalBytes)}）。\n\n${dir}\n\n同时会清空旧截图记录。\n任务进度、配置和助手文件不会受影响。\n\n确定清空吗？`;
    if (!window.confirm(message)) return;
    ui.screenshotBusy = true;
    updateHelperUI();
    showToast(`正在清空 ${total} 张游戏截图…`, { duration: 9000 });
    try {
      const res = await fetch('/api/screenshot/clear', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: '{}' });
      const data = await res.json().catch(() => ({}));
      if (!res.ok) {
        showToast('清空截图失败：' + ((data && data.error) || ('HTTP ' + res.status)), { type: 'danger', duration: 8000 });
        return;
      }
      const deleted = Math.max(0, Number(data.deleted) || 0);
      const freed = Math.max(0, Number(data.bytes) || 0);
      const failed = Math.max(0, Number(data.failed) || 0);
      if (failed > 0) {
        showToast(`已删除 ${deleted} 张，释放约 ${formatByteSize(freed)}；另有 ${failed} 张无法删除${data.error ? '：' + data.error : ''}`, { type: 'danger', duration: 9000 });
      } else if (!data.ok) {
        showToast('清空截图失败：' + (data.error || '悬浮窗助手没有返回结果'), { type: 'danger', duration: 8000 });
      } else if (deleted > 0) {
        showToast(`已清空 ${deleted} 张游戏截图，释放约 ${formatByteSize(freed)}。`, { type: 'success', duration: 6500 });
      } else {
        showToast('游戏截图目录里没有可清空的截图。', { duration: 5000 });
      }
    } catch (err) {
      showToast('清空截图失败：' + err.message, { type: 'danger', duration: 8000 });
    } finally {
      ui.screenshotBusy = false;
      updateHelperUI();
      refreshHelperStatus();
    }
  }
  async function performPathAction(action, kind) {
    const isLog = kind === 'log';
    if (!helperAvailable()) { showToast('桌面悬浮窗助手没有连接，无法修改路径。', { type: 'danger', duration: 5500 }); return; }
    const card = document.querySelector('[data-path-card="' + kind + '"]');
    const result = card ? card.querySelector('.screenshot-dir-result') : null;
    const buttons = card ? Array.from(card.querySelectorAll('button')) : [];
    buttons.forEach(btn => { btn.disabled = true; });
    const actionName = action === 'auto' ? '自动识别路径' : '更改路径';
    if (result) {
      result.hidden = false;
      result.textContent = action === 'auto' ? '正在自动识别路径…' : '请在弹出的窗口中选择' + (isLog ? '游戏日志目录' : '游戏截图目录') + '…';
    }
    try {
      const url = action === 'auto'
        ? (isLog ? '/api/logs/auto-detect' : '/api/screenshot/auto-detect')
        : (isLog ? '/api/logs/select-dir' : '/api/screenshot/select-dir');
      const res = await fetch(url, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: '{}' });
      const data = await res.json().catch(() => ({}));
      if (!res.ok || data.ok === false) throw new Error((data && data.error) || actionName + '失败');
      await refreshHelperStatus();
      updatePathHealthUI();
      if (ui.modal === 'pathCheck') {
        if (!pathHealthIssues().length) {
          closeModal();
          showToast('路径检查通过，可以正常使用', { type: 'success', duration: 5500 });
          return;
        }
        renderModal();
        showToast(action === 'auto' ? '仍未识别到全部路径，请点“更改路径”手动选择' : '路径仍有问题，请重新检查', { type: 'danger', duration: 6500 });
        return;
      }
      if (ui.modal === 'profile') renderModal();
      const currentPath = isLog ? (data.logPath || '') : (data.dir || '');
      let message;
      if (data.changed) message = (isLog ? '游戏日志路径已更新：' : '游戏截图路径已更新：') + currentPath;
      else if (action === 'auto') message = '自动识别成功，当前路径：' + currentPath;
      else message = '路径未更改，当前仍为：' + currentPath;
      showToast(message, { type: 'success', duration: 5500 });
    } catch (err) {
      const message = err && err.message ? err.message : String(err);
      if (ui.modal === 'pathCheck') renderModal();
      else if (result) { result.hidden = false; result.textContent = actionName + '失败：' + message; }
      showToast(actionName + '失败：' + message, { type: 'danger', duration: 6500 });
    } finally {
      buttons.forEach(btn => { if (document.contains(btn)) btn.disabled = false; });
    }
  }
  async function savePriceDisplaySetting(milliseconds) {
    if (!helperAvailable()) { showToast('桌面悬浮窗助手没有连接，无法修改价格浮窗显示时间。', { type: 'danger', duration: 5500 }); return; }
    const result = $('[data-price-display-result]');
    if (result) { result.hidden = false; result.textContent = '正在保存…'; }
    const buttons = $$('[data-save-price-display], [data-reset-price-display]');
    buttons.forEach(btn => { btn.disabled = true; });
    try {
      const res = await fetch('/api/price-display', {
        method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ milliseconds })
      });
      const data = await res.json().catch(() => ({}));
      if (!res.ok || data.ok === false) throw new Error((data && data.error) || '保存价格浮窗显示时间失败');
      await refreshHelperStatus();
      if (ui.modal === 'profile') renderModal();
      showToast('价格浮窗显示时间已设为 ' + priceDisplaySecondsLabel(data.priceDisplayMilliseconds) + ' 秒', { type: 'success', duration: 4500 });
    } catch (err) {
      const message = err && err.message ? err.message : String(err);
      const current = $('[data-price-display-result]');
      if (current) { current.hidden = false; current.textContent = '保存失败：' + message; }
      showToast('保存失败：' + message, { type: 'danger', duration: 6500 });
    } finally {
      $$('[data-save-price-display], [data-reset-price-display]').forEach(btn => { if (document.contains(btn)) btn.disabled = !helperAvailable(); });
    }
  }
  function savePriceDisplayFromForm() {
    const input = $('#price-display-seconds');
    const raw = input ? String(input.value || '').trim() : '';
    const seconds = Number(raw);
    if (!raw || !Number.isFinite(seconds) || seconds < 0.5 || seconds > 10) {
      const result = $('[data-price-display-result]');
      if (result) { result.hidden = false; result.textContent = '请输入 0.5 到 10 之间的秒数。'; }
      if (input) { input.focus(); if (input.select) input.select(); }
      showToast('价格浮窗显示时间需在 0.5 到 10 秒之间', { type: 'danger', duration: 5500 });
      return;
    }
    savePriceDisplaySetting(Math.round(seconds * 1000));
  }
  async function changeAutoCleanSetting(rawValue) {
    const sel = $('#helper-auto-clean-select');
    if (!sel) return;
    if (!helperAvailable()) { showToast('桌面悬浮窗助手没有连接，无法设置自动清理。', { type: 'danger', duration: 5500 }); return; }
    const seconds = Number(rawValue) || 0;
    const enabled = seconds > 0;
    const previous = ui.helper && ui.helper.autoCleanScreenshots ? String(Number(ui.helper.autoCleanIntervalSeconds) || 3600) : '0';
    if (enabled) {
      const dir = (ui.helper && ui.helper.screenshotDir) || '';
    const message = '开启后，应用运行期间会' + autoCleanIntervalLabel(seconds) + '自动永久删除游戏截图目录里的全部图片：\n\n' + dir + '\n\n任务进度、配置和日志不会受影响。若到清理时间时应用未运行，下次启动后会执行到期的清理。\n\n确定开启“定时自动清理截图”吗？';
      if (!window.confirm(message)) { sel.value = previous; updateHelperUI(); return; }
    }
    sel.disabled = true;
    try {
      const res = await fetch('/api/screenshot/auto-clean', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ enabled: enabled, intervalSeconds: seconds || 3600 })
      });
      const data = await res.json().catch(() => ({}));
      if (!res.ok || !data || !data.ok) throw new Error((data && data.error) || '自动清理设置失败');
      if (ui.helper) {
        ui.helper.autoCleanScreenshots = !!data.autoCleanScreenshots;
        ui.helper.autoCleanIntervalSeconds = Number(data.autoCleanIntervalSeconds) || 3600;
        ui.helper.autoCleanNextRunUtc = data.autoCleanNextRunUtc;
        ui.helper.autoCleanLastRunUtc = data.autoCleanLastRunUtc;
        ui.helper.autoCleanLastSummary = data.autoCleanLastSummary || '';
      }
      showToast(enabled ? '已开启定时清理截图：' + autoCleanIntervalLabel(ui.helper.autoCleanIntervalSeconds) : '已关闭定时清理截图', { type: enabled ? 'success' : undefined, duration: 5000 });
      sel.blur();
      updateHelperUI();
      refreshHelperStatus();
    } catch (err) {
      sel.value = previous;
      updateHelperUI();
      showToast('自动清理设置失败：' + (err.message || err), { type: 'danger', duration: 6500 });
    } finally {
      sel.disabled = false;
    }
  }
  async function helperLock() {
    if (!helperAvailable()) return;
    const hkText = helperHotkeyText();
    if (ui.helper.hotkeyOk === false) { showToast(hkText + ' 热键被占用，锁定按钮已禁用；请在设置里更换快捷键，或用托盘菜单手动锁定/解锁', { type: 'danger', duration: 5200 }); return; }
    try {
      const res = await fetch('/api/lock', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: '{}' });
      const data = await res.json();
      if (data && data.ok) {
        ui.helper.locked = true;
        updateHelperUI();
        showToast('窗口已置顶，已开启鼠标穿透，按 ' + hkText + ' 解锁', { type: 'success', duration: 3600 });
      } else {
        showToast('锁定失败：' + ((data && data.error) || '未找到任务板窗口'), { type: 'danger' });
      }
    } catch (err) { showToast('桌面悬浮窗助手没有响应', { type: 'danger' }); }
  }
  async function helperToggleSync() {
    if (!helperAvailable()) return;
    const next = !ui.helper.readLogs;
    try {
      const res = await fetch('/api/config', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ readLogs: next }) });
      const data = await res.json();
      if (data && data.ok) {
        ui.helper.readLogs = next;
        updateHelperUI();
        if (next) pullHelperLogs();
        showToast(next ? '已开启游戏日志自动同步' : '已关闭游戏日志自动同步', { type: next ? 'success' : undefined });
      } else {
        showToast('设置同步开关失败', { type: 'danger' });
      }
    } catch (err) { showToast('桌面悬浮窗助手没有响应', { type: 'danger' }); }
  }
  async function pullHelperLogs(manual = false) {
    if (!helperAvailable()) {
      if (manual) showToast('桌面悬浮窗助手未连接，无法手动同步日志。', { type: 'danger', duration: 5200 });
      return;
    }
    if (!manual && !ui.helper.readLogs) return;
    if (ui.helperLogBusy) {
      if (manual) showToast('正在同步，请稍候…', { duration: 2600 });
      return;
    }
    ui.helperLogBusy = true;
    if (manual) { ui.helperManualSyncing = true; updateHelperUI(); }
    try {
      const res = manual
        ? await fetch('/api/log-progress/refresh', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: '{}' })
        : await fetch('/api/log-progress', { cache: 'no-store' });
      if (!res.ok) {
        if (manual) showToast('手动同步失败：助手没有正确响应。', { type: 'danger', duration: 6000 });
        return;
      }
      const data = await res.json();
      if (manual && data && data.ok === false) {
        showToast('手动同步失败：' + ((data && data.error) || '无法读取游戏日志'), { type: 'danger', duration: 6500 });
        return;
      }
      const events = Array.isArray(data && data.events) ? data.events : [];
      let applied = 0, completed = 0, trackedAdded = 0, failedAdded = 0, changed = false, modeSwitched = false, syncNoticeShown = false;
      if (!hadSavedState && data && (data.lastMode === 'pvp' || data.lastMode === 'pve')) {
        if (data.lastMode !== state.mode) {
          state.mode = data.lastMode;
          modeSwitched = true;
        }
        hadSavedState = true;
      }
      events.forEach(ev => {
        if (!ev || !ev.id) return;
        const mode = ev.mode === 'pvp' || ev.mode === 'pve' ? ev.mode : null;
        if (!mode) return;
        const tasks = DATA.tasks[mode];
        if (!tasks[ev.task] && archivedTasks[mode].has(ev.task)) addWikiTask(mode,archivedTasks[mode].get(ev.task));
        if (!tasks[ev.task] || tasks[ev.task].story) return;
        const id = ev.task;
        // Earlier builds marked unknown events as synced before resolving the ID.
        const syncKey = tasks[id].src === 'wiki-feed' ? 'wiki-' + ev.id : ev.id;
        if (state.synced[syncKey]) return;
        state.synced[syncKey] = true; changed = true;
        const eventStatus = ev.status === 'tracked' || ev.status === 'failed' ? ev.status : 'done';
        const doneMap = state.done[mode], trackedMap = state.tracked[mode], failedMap = state.failed[mode];
        let touched = false;
        if (eventStatus === 'done') {
          if (!doneMap[id]) { doneMap[id] = true; completed++; touched = true; }
          if (trackedMap[id]) { delete trackedMap[id]; touched = true; }
          if (failedMap[id]) { delete failedMap[id]; touched = true; }
        } else if (eventStatus === 'failed') {
          if (doneMap[id]) return;
          if (!failedMap[id]) { failedMap[id] = true; failedAdded++; touched = true; }
          if (trackedMap[id]) { delete trackedMap[id]; touched = true; }
        } else {
          if (doneMap[id]) return;
          if (trackedMap[id] !== true || failedMap[id]) { trackedMap[id] = true; trackedAdded++; touched = true; }
          if (failedMap[id]) delete failedMap[id];
        }
        if (touched) applied++;
      });
      if (data && (data.logPath !== undefined || data.logError !== undefined)) {
        ui.helper.logPath = data.logPath || '';
        ui.helper.logError = data.logError || '';
        updateHelperUI();
      }
      if (changed || modeSwitched) {
        saveState();
        if (applied || modeSwitched) {
          recompute(); renderAll();
        }
        const syncParts = [];
        if (trackedAdded) syncParts.push(`已接取 ${trackedAdded} 个`);
        if (completed) syncParts.push(`已完成 ${completed} 个`);
        if (failedAdded) syncParts.push(`失败 ${failedAdded} 个`);
        if (syncParts.length) {
          showToast(`${manual ? '手动同步完成：' : '已根据游戏日志同步任务：'}${syncParts.join(' · ')}`, { type: 'success', duration: 5200 });
          syncNoticeShown = true;
        }
      }
      if (manual && !syncNoticeShown) {
        showToast('手动同步完成：没有发现新的任务进度', { type: 'success', duration: 4200 });
      }
    } catch (err) {
      if (manual) showToast('手动同步失败：助手没有响应。', { type: 'danger', duration: 6000 });
    } finally {
      ui.helperLogBusy = false;
      if (manual) { ui.helperManualSyncing = false; updateHelperUI(); }
    }
  }
  const archivedTasks = {pve:new Map(), pvp:new Map()};
  // Apply each mode independently. Existing hand-curated and story entries win.
  function addWikiTask(mode, row) {
    const id = row.id;
    if (!/^[a-f0-9]{24}$/.test(id) || !/^[a-f0-9]{24}$/.test(row.tr) ||
        !row.name || !Array.isArray(row.goals)) return false;
    const old = DATA.tasks[mode][id];
    if (old && (old.src !== 'wiki-feed' || JSON.stringify(old.wobj) === JSON.stringify(row.goals))) return false;
    const mapsIn = text => [...DATA.maps.filter(m => text.includes(m.n)).map(m => m.k), ...(text.includes('末路') ? ['dead-end'] : [])];
    const declared = mapsIn(row.map || '');
    const obj = row.goals.map(t => {
      const maps = mapsIn(t);
      const o = { t, type:'wiki', optional:false, maps:maps.length ? maps : declared,
        raid: !/^(上交|交给|藏身处建造|向.+上交|与.+交谈)/.test(t) };
      if (/MS2000.*标记/.test(t)) o.bring = {ids:['5991b51486f77447b112d44f'],c:1};
      return o;
    });
    DATA.tasks[mode][id] = {
      id, name:row.name, en:'', tr:row.tr, lv:Number(row.level) || 0, ll:1, otherLL:[], rep:[], fac:'',
      maps:declared, mapLabel:row.map, core:!!row.core, kappa:false, dspt:false,
      intro:'中文 Wiki 新增任务，接取条件和奖励请在游戏内确认。', quote:'', img:'', upd:'',
      wiki:'https://www.eftarkov.com/task/'+id, wobj:row.goals, obj, fobj:false,
      req:[], fails:[], cols:[], keys:[], km:{}, start:[], use:[], rw:{}, soft:[], src:'wiki-feed'
    };
    delete ui.searchCache[mode][id];
    if (!old) DATA.order[mode].push(id);
    return true;
  }

  async function refreshTaskCatalog() {
    try {
      const res = await fetch('/api/task-catalog', {cache:'no-store'});
      if (!res.ok) return;
      const feed = await res.json();
      let changed = false;
      for (const mode of MODES) for (const row of feed.lists?.[mode] || []) {
        if (row.archived) {
          archivedTasks[mode].set(row.id,row);
          if (!['done','tracked','failed','deferred','priority'].some(k=>state[k][mode][row.id])) continue;
        }
        if (addWikiTask(mode,row)) changed = true;
      }
      if (changed) {
        recompute();
        renderAll();
        pullHelperLogs();
      }
      if (feed.pending) setTimeout(refreshTaskCatalog, 3000);
    } catch (_) { /* Keep local tasks when the desktop service is unavailable. */ }
  }

  async function detectHelper() {
    bsgTimeout = setTimeout(() => showBsgStatus(null), 12000);
    if (!/^https?:$/.test(location.protocol)) return;
    if (!/^(127\.0\.0\.1|localhost)$/.test(location.hostname)) return;
    try {
      const res = await fetch('/api/status', { cache: 'no-store' });
      if (!res.ok) return;
      const st = await res.json();
      if (!st || !st.helper) return;
      refreshTaskCatalog();
      ui.helper = st; showBsgStatus(st.bsgStatus);
      consumeHelperMapOnlyHotkey(st.mapOnlyHotkeySequence);
      if (!hadSavedState && (st.lastMode === 'pvp' || st.lastMode === 'pve')) {
        if (st.lastMode !== state.mode) {
          state.mode = st.lastMode;
          saveState(); recompute(); renderAll();
        }
        hadSavedState = true;
      }
      document.title = '塔科夫工具';
      document.body.classList.add('helper-mode');
      updateHelperUI();
      syncPureMapWindow();
      handleLiveMapStatus(st.liveMap);
      updatePathHealthUI();
      maybePromptStartupPathCheck();
      try {
        if (!sessionStorage.getItem('tqo-helper-hint')) {
          sessionStorage.setItem('tqo-helper-hint', '1');
          showToast('桌面悬浮窗已连接。游戏请用无边框窗口模式；' + helperHotkeyText() + ' 锁定 / 解锁鼠标', { type: 'success', duration: 6500 });
        }
      } catch (err) {}
      if (!ui.helperStatusTimer) {
        ui.helperStatusTimer = setInterval(refreshHelperStatus, 900);
        ui.helperLogTimer = setInterval(pullHelperLogs, 2600);
      }
      if (!ui.updateCheckStarted) {
        ui.updateCheckStarted = true;
        setTimeout(function () { checkForUpdates(false); }, 1000);
      }
      pullHelperLogs();
    } catch (err) { /* ordinary file:// or standalone HTTP page */ }
  }

  /* ------------------------------------------------------------------------
     Drawer (task details)
     ------------------------------------------------------------------------ */
  function openTask(id, fromDrawer = false) {
    if (!currentTasks()[id]) {
      showToast('这个任务不在当前模式的清单中', { type: 'danger' });
      return;
    }
    if (fromDrawer && ui.drawerId && ui.drawerId !== id) ui.drawerStack.push(ui.drawerId);
    if (!fromDrawer) ui.drawerStack = [];
    ui.drawerId = id;
    ui.drawerScroll = 0;
    renderDrawer();
    const close = $('.drawer .drawer-close'); if (close) close.focus({ preventScroll: true });
  }
  function closeDrawer() {
    ui.drawerId = null; ui.drawerStack = []; ui.drawerScroll = 0;
    renderDrawer();
    if (ui.lastFocus && document.contains(ui.lastFocus)) ui.lastFocus.focus({ preventScroll: true });
    ui.lastFocus = null;
  }
  function backDrawer() {
    if (!ui.drawerStack.length) return;
    ui.drawerId = ui.drawerStack.pop();
    ui.drawerScroll = 0;
    renderDrawer();
  }
  function keyListForTask(t) {
    const ids = [];
    (t.keys || []).forEach(k => { if (k.id && !ids.includes(k.id)) ids.push(k.id); });
    Object.values(t.km || {}).forEach(arr => (arr || []).forEach(id => { if (id && !ids.includes(id)) ids.push(id); }));
    return ids;
  }
  function keyMapsFor(t, id) {
    const maps = [];
    Object.keys(t.km || {}).forEach(mk => { if ((t.km[mk] || []).includes(id) && !maps.includes(mk)) maps.push(mk); });
    return maps;
  }
  function reqRowHTML(info, t, key) {
    const missing = info.missing;
    const linkName = missing ? esc(info.name) : (info.pt ? esc(info.pt.name) : esc(info.name));
    const nameHTML = missing ? `<b>${linkName}</b>` : `<button type="button" class="req-link" data-open-task="${esc(info.pt.id)}"><b>${linkName}</b></button>`;
    return `<div class="req-row">
      <span class="req-icon ${info.stateClass}" aria-hidden="true">${missing ? icon('info') : (info.ok ? icon('check') : icon('x'))}</span>
      <div class="req-copy">${nameHTML} <span class="muted">· 前置任务</span>${missing ? '<small>当前模式的任务数据里没有这一条，判断门槛时已忽略；请以游戏内为准。</small>' : (info.reason ? `<small>${esc(info.reason)}</small>` : '')}</div>
      <span class="req-state ${info.stateClass}">${esc(info.state)}</span>
    </div>`;
  }
  let storyBusy=false, storyMessage='';
  function refreshStoryCapture(){
    const btn=$('[data-story-capture]');
    if (!btn) return;
    const active=!!ui.helper?.screenshotActive;
    btn.textContent=active?'停止截图':'开始截图';
    btn.disabled=storyBusy||!helperAvailable();
    btn.classList.toggle('capturing',active);
    $('#story-report').textContent=storyBusy?storyMessage:active?'采集中 · '+(ui.helper.screenshotCount||0)+' 张 · 已暂停识价':storyMessage||'点击开始后用游戏截图键截取章节，停止后自动更新进度。';
  }
  function storySummary(t) {
    if(isDone(t.id)) return '章节已完成';
    const n=t.obj.filter(o=>state.storyCurrent[state.mode][o.id]&&!storyStepDone(t,o)).length;
    return [n?'当前 '+n+' 项':'',storyCount(t)?'已勾选 '+storyCount(t)+' 项':''].filter(Boolean).join(' · ')||'暂无步骤记录';
  }
  function parseStoryShot(data, fallback) {
    if(!data.ok || !data.lines?.length) return null;
    const norm=s=>s.normalize('NFKC').toLowerCase().replace(/[^a-z0-9一-龥]/g,'').replace(/己经/g,'已经').replace(/bo[eg]aty[r]?(?=小队)/g,'bogatyr');
    const lines=data.lines.map(l=>({...l,key:norm(l.text)}));
    const header=lines.filter(l=>l.y>data.height*.07 && l.y<data.height*.24);
    const chapters=story.chapters.filter(t=>header.some(l=>[t.name,t.en].some(n=>n && l.key===norm(n))));
    if(chapters.length!==1) return null;
    const chapter=chapters[0];
    const modes=new Set(lines.filter(l=>l.y>data.height*.87 && /pv[ep]$/.test(l.key)).map(l=>l.key.slice(-3)));
    if(modes.size>1) return null;
    const mode=[...modes][0]||fallback;
    const title=header.find(l=>[norm(chapter.name),norm(chapter.en||'')].includes(l.key));
    const status=header.filter(l=>l.x>title.x && Math.abs(l.y-title.y)<data.height*.035);
    const complete=status.some(l=>['完成','已完成','completed'].includes(l.key));
    const active=status.some(l=>['激活','已激活','active'].includes(l.key));
    const matches=new Map();
    // The English OCR pass also returns fragments inside Chinese labels.
    // Only accept a checkbox aligned with the chapter's left margin.
    for (const line of lines) {
      if(!line.box || line.y<data.height*.25 || Math.abs(line.x-title.x)>data.height*.04) continue;
      const row=lines.filter(l=>Math.abs(l.y-line.y)<data.height*.009 && l.x>=line.x && l.x<data.width*.72).sort((a,b)=>a.x-b.x);
      const text=norm(row.map(l=>l.text).join(''));
      const found=chapter.obj.filter(o=>[o.t,...(o.alias||[])].some(s=>norm(s).length>=4 && text.includes(norm(s))));
      if(found.length===1) matches.set(found[0].id,line.box);
    }
    return complete||active||matches.size?{chapter,mode,complete,active,matches}:null;
  }
  async function stopStoryCapture(){
    const fallback=state.mode;
    storyBusy=true;storyMessage='正在停止截图…';refreshStoryCapture();
    try{
      const batch=await (await fetch('/api/screenshot/stop',{method:'POST',body:'story'})).json();
      if(!batch.ok) throw Error(batch.error);
      Object.assign(ui.helper,{screenshotActive:false,storyBatchCount:batch.count});
      const results=[];
      for(let i=0;i<batch.count;i++){
        storyMessage=`已恢复识价 · 正在识别 ${i+1} / ${batch.count}`;
        refreshStoryCapture();
        try{
          const image=await (await fetch('/api/story-ocr',{method:'POST',body:'batch:'+i})).json();
          const result=parseStoryShot(image,fallback);
          if(result)results.push(result);
        }catch{ /* A missing or unreadable file does not invalidate the rest. */ }
      }
      const changes=new Map(), chapters=new Set(), goals=new Set();
      function set(group,mode,id,value){
        const key=group+mode+id;
        const obj=state[group][mode];
        if(!changes.has(key))changes.set(key,{obj,id,old:obj[id]});
        changes.get(key).next=value;
        if(value)obj[id]=true;else delete obj[id];
      }
      for(const {chapter,mode,active,complete,matches} of results){
        const id=chapter.id;
        chapters.add(mode+id);
        if(complete){
          set('done',mode,id,true);set('tracked',mode,id,false);set('failed',mode,id,false);
          for(const [step,box] of matches)if(box==='marked')set('storySteps',mode,step,true);
          continue;
        }
        if(state.done[mode][id])continue;
        if(active){set('tracked',mode,id,true);set('failed',mode,id,false);}
        for(const [step,box] of matches){
          goals.add(mode+step);
          const done=box==='marked'||!!state.storySteps[mode][step];
          set('storySteps',mode,step,done);set('storyCurrent',mode,step,true);
        }
      }
      const skipped=batch.count-results.length;
      storyMessage=batch.count?`识别 ${results.length}/${batch.count} 张 · ${chapters.size} 个章节 · ${goals.size} 项目标`+(skipped?` · 跳过 ${skipped} 张`:''):'未发现新截图，已恢复识价。';
      if(results.length){
        afterMutation();
        showToast(storyMessage,{type:'success',duration:10000,actionLabel:'撤销',onAction:()=>{
          for(const {obj,id,old,next} of changes.values()){
            if(!!obj[id]!==next)continue;
            if(old)obj[id]=old;else delete obj[id];
          }
          storyMessage='已撤销本批更新';afterMutation();
        }});
      }
    }catch(e){storyMessage='同步失败，'+e.message;showToast(storyMessage,{type:'danger'});}
    finally{storyBusy=false;refreshStoryCapture();}
  }

  function storyStepDone(t,o) {
    return !!state.storySteps[state.mode][o.id] || (isDone(t.id) && !o.optional);
  }
  function storyCount(t) { return t.obj.filter(o => storyStepDone(t,o)).length; }
  function storyDetails(t) {
    return `<section class="drawer-section story-checks">
      ${isDone(t.id)?'<p>章节已完成，已勾选主线步骤。分支保留原记录，取消整章完成可恢复逐项编辑。</p>':''}
      ${t.obj.map((o,i) => `<label class="story-step"><input type="checkbox" data-story-step="${o.id}" ${storyStepDone(t,o) ? 'checked' : ''} ${isDone(t.id)&&!o.optional?'disabled':''}><span>${i+1}. ${!storyStepDone(t,o)&&state.storyCurrent[state.mode][o.id]?'【当前】':''}${o.optional ? '【分支】' : ''}${esc(o.t)}${o.maps.length ? `<small>${esc(o.maps.map(mapName).join(' / '))}</small>` : ''}</span></label>`).join('')}
    </section>`;
  }
  function renderDrawer() {
    const root = $('#drawer-root');
    if (!root) return;
    if (!ui.drawerId) {
      root.innerHTML = '';
      if (!ui.modal) document.body.classList.remove('drawer-open');
      return;
    }
    const t = currentTasks()[ui.drawerId];
    if (!t) { ui.drawerId = null; root.innerHTML = ''; return; }
    const st = statusOf(t.id);
    const gate = gateOf(t.id);
    const tracked = state.tracked[state.mode][t.id] === true;
    const mapKey = currentMap();
    const mapApplies = taskAppliesToMap(t, mapKey);
    const nonraid = isNonRaidTask(t);
    const canTrack = st !== 'done' && st !== 'failed';
    const hasBack = ui.drawerStack.length > 0;
    const s = { state: st, gate };

    const gateIcon = st === 'done' ? 'check' : st === 'failed' ? 'x' : (st === 'ready' ? 'check' : st === 'tracked' ? 'pin' : 'lock');
    let gateTitle = '', gateDesc = '';
    if (st === 'done') { gateTitle = '已完成'; gateDesc = '这个任务已经从未完成列表移除。需要时可以在下方撤销完成标记。'; }
    else if (st === 'failed') { gateTitle = '已标记为失败'; gateDesc = '失败状态会用于判断“需要前置失败”的任务。你可以在下方撤销这个标记。'; }
    else if (st === 'tracked') { gateTitle = gate.ok ? '已接取，进行中' : '已手动追踪，但前置尚未满足'; gateDesc = gate.ok ? '它已被你加入本趟准备；下面列出完整的目标、钥匙和携带物。' : '前置任务尚未满足；仍可在此查看目标、钥匙和携带物。'; }
    else if (st === 'ready') { gateTitle = '前置已满足'; gateDesc = '前置任务已完成。角色等级、阵营、商人 LL 与声望仍需在游戏内确认；接取后可以在当前地图推进。'; }
    else { gateTitle = '前置条件未满足'; gateDesc = '请先完成前置任务；如果已经接取，也可以手动追踪，让它出现在下图准备中。角色等级、阵营、商人等级与声望以游戏内为准。'; }
    const mapNote = nonraid
      ? '战局外任务：交付、改装或出售在仓库 / 商人处完成，不需要进入地图。'
      : (mapKey === 'all'
        ? (mapApplies ? '该任务至少在一张地图上可推进；到“全地图总览”选择具体地图查看。' : '该任务当前没有可进入战局推进的目标。')
        : (mapApplies ? `当前地图【${mapName(mapKey)}】有可推进目标。` : `当前地图【${mapName(mapKey)}】暂时没有可推进目标。`));
    const reasons = (!gate.ok) ? gate.reasons : [];
    const warnings = gate.warnings || [];

    // Requirements: direct conditions
    const reqRows = [];
    const referenceRow = (title, note) => `<div class="req-row"><span class="req-icon info">${icon('info')}</span><div class="req-copy"><b>${title}</b><small>${note}</small></div><span class="req-state info">游戏内确认</span></div>`;
    if(t.src!=="wiki-feed" || t.lv) reqRows.push(referenceRow(`角色等级 ≥ ${t.lv}`, '任务资料 · 请在游戏内确认'));
    if (t.fac) {
      reqRows.push(referenceRow(`仅限 ${esc(t.fac)} 阵营`, '任务资料 · 请在游戏内确认'));
    }
    if(t.src!=="wiki-feed") reqRows.push(referenceRow(`${esc(traderName(t.tr))} 忠诚度 ≥ LL${t.ll}`, '任务资料 · 请在游戏内确认'));
    (t.otherLL || []).forEach(x => {
      reqRows.push(referenceRow(`${esc(traderName(x.tr))} 忠诚度 ≥ LL${x.v}`, '任务资料 · 请在游戏内确认'));
    });
    (t.rep || []).forEach(x => {
      reqRows.push(referenceRow(`${esc(traderName(x.tr))} 声望 ${esc(x.cmp || '>=')} ${repText(x.v)}`, '任务资料 · 请在游戏内确认'));
    });
    let missingReqWarnings = [];
    (t.req || []).forEach(r => {
      const info = reqInfo(r, derived);
      if (info.missing) missingReqWarnings.push(info.name);
      reqRows.push(reqRowHTML(info, t, r.id));
    });

    const keyIds = keyListForTask(t);
    const keyRows = keyIds.map(id => {
      const provided = isProvidedItem(t, id);
      const maps = keyMapsFor(t, id);
      const tags = [];
      if (provided) tags.push('<span class="tag green">接取后邮件领取</span>');
      if (maps.length) tags.push(`<span class="tag">${esc(maps.map(mapName).join('、'))}</span>`);
      tags.push(`<span class="tag">钥匙</span>`);
      return `<div class="item-row">${itemIconHTML(id)}<div class="item-copy"><div class="item-name">${esc(itemName(id))}</div><div class="item-tags">${tags.join('')}</div></div></div>`;
    });
    const bringRows = [];
    taskBringRequirements(t).forEach(g => {
      const names = (g.ids || []).map(itemName).join(' / ');
      const tags = [];
      if (g.any) tags.push('<span class="tag amber">任选其一</span>');
      tags.push(`<span class="tag">${esc(mapListText(g.maps))}</span>`);
      bringRows.push(`<div class="item-row">${itemIconHTML(g.ids[0])}<div class="item-copy"><div class="item-name">${esc(names)} <span class="item-count">×${g.c || 1}</span></div><div class="item-tags">${tags.join('')}</div></div></div>`);
    });
    const collectRows = (t.cols || []).map(c => {
      const tags = [];
      if (c.fir) tags.push('<span class="tag amber">需战局中找到</span>');
      (c.tags || []).forEach(tag => { if (tag) tags.push(`<span class="tag">${esc(tag)}</span>`); });
      const note = c.id ? '' : '';
      return `<div class="item-row">${itemIconHTML(c.id)}<div class="item-copy"><div class="item-name">${esc(itemName(c.id))} <span class="item-count">×${c.c || 1}</span></div><div class="item-tags">${tags.join('')}</div></div></div>`;
    });
    const startRows = (t.start || []).map(sItem => `<div class="item-row">${itemIconHTML(sItem.id)}<div class="item-copy"><div class="item-name">${esc(itemName(sItem.id))} <span class="item-count">×${sItem.c || 1}</span></div><div class="item-tags"><span class="tag green">接取后邮件领取</span></div></div></div>`);
    const useRows = (t.use || []).map(u => `<div class="item-row">${itemIconHTML(u.id)}<div class="item-copy"><div class="item-name">${esc(itemName(u.id))}</div><div class="item-tags">${(u.tags || []).slice(0, 4).map(tag => `<span class="tag">${esc(tag)}</span>`).join('')}</div></div></div>`);

    const rewardCards = [];
    if (t.rw && t.rw.exp) rewardCards.push(`<div class="reward-card"><div class="reward-label">${icon('target')}经验值</div><div class="reward-value">+${numberFormat(t.rw.exp)} EXP</div></div>`);
    ((t.rw && t.rw.standing) || []).forEach(x => rewardCards.push(`<div class="reward-card"><div class="reward-label">${icon('flag')}商人好感</div><div class="reward-value">${esc(traderName(x.tr))} ${x.v >= 0 ? '+' : ''}${x.v}</div></div>`));
    const rewardItems = ((t.rw && t.rw.items) || []).map(x => `<div class="reward-line">${icon('gift')}<span>${esc(itemName(x.id))} <span class="item-count">×${x.c || 1}</span></span></div>`).join('');
    const rewardUnlocks = ((t.rw && t.rw.unlocks) || []).map(x => `<div class="reward-line">${icon('unlock')}<span>${esc(traderName(x.tr))} LL${x.lvl} 解锁 ${x.id ? esc(itemName(x.id)) : ''}${x.c > 1 ? ' ×' + x.c : ''}</span></div>`).join('');
    const rewardLines = ((t.rw && t.rw.lines) || []).map(x => `<div class="reward-line">${icon('gift')}<span>${esc(x)}</span></div>`).join('');
    const rewardHTML = (rewardCards.length || rewardItems || rewardUnlocks || rewardLines) ? `<div class="reward-grid">${rewardCards.join('')}</div>${(rewardItems || rewardUnlocks || rewardLines) ? `<div class="reward-list">${rewardItems}${rewardUnlocks}${rewardLines}</div>` : ''}` : `<div class="pack-empty">${icon('gift')}Wiki 条目未提供奖励详情，可以点底部链接查看原页。</div>`;

    const failRows = (t.fails || []).map(f => {
      const ft = currentTasks()[f.id];
      const nm = ft ? ft.name : (f.name || '未知任务');
      const states = (f.st || ['complete']).map(x => x === 'complete' ? '已完成' : x === 'failed' ? '失败' : x === 'active' ? '进行中' : x).join(' / ');
      return `<div class="fail-note">${icon('alert')}<span>若 <b>${esc(nm)}</b> 处于「${esc(states)}」状态，本任务可能会失败或关闭。</span></div>`;
    }).join('');

    const warningsHTML = warnings.length ? warnings.map(w => `<div class="gate-warning">${icon('info')}<span>${esc(w)}</span></div>`).join('') : '';
    const objectivesHTML = (t.wobj || []).length ? `<ol class="objective-numbered">${t.wobj.map((txt, i) => `<li><span class="obj-num">${i + 1}</span><span>${esc(txt)}</span></li>`).join('')}</ol>` : '<div class="pack-empty">Wiki 条目暂时没有目标文本。</div>';
    const locationGroups = multiLocationObjectiveGroups(t);
    const groupedObjectiveCount = locationGroups.reduce((total, group) => total + group.objectives.length, 0);
    const objectivesSectionHTML = locationGroups.length
      ? `<section class="drawer-section">
          <h3 class="drawer-section-title">${icon('target')}任务目标 <span class="count">${groupedObjectiveCount}</span><span class="section-kicker">按地点划分</span></h3>
          <div class="location-group-note">${icon('info')}<span>按任务需求中的地点整理；当前日志只能同步整条任务状态，各地点的完成情况请在游戏内确认。</span></div>
          ${locationObjectiveGroupsHTML(locationGroups)}
          ${(t.wobj || []).length ? `<details class="more-box location-wiki-original"><summary>${icon('list')}Wiki 原文目标 <span class="tag">${t.wobj.length} 项</span>${icon('chevron', 'chevron')}</summary><div class="more-box-inner">${objectivesHTML}</div></details>` : ''}
        </section>`
      : `<section class="drawer-section">
          <h3 class="drawer-section-title">${icon('target')}任务目标 <span class="count">${(t.wobj || []).length}</span><span class="section-kicker">Wiki 原文</span></h3>
          ${objectivesHTML}
        </section>`;

    root.innerHTML = `<div class="drawer-backdrop" data-close-drawer></div>
      <aside class="drawer" role="dialog" aria-modal="true" aria-label="${esc(t.name)} 任务详情">
        <header class="drawer-head">
          <div class="drawer-topline">
            <div class="drawer-topline-left">
              ${hasBack ? `<button type="button" class="drawer-back" data-drawer-back>${icon('arrowLeft')}返回</button>` : ''}
              <span class="eyebrow">TASK DOSSIER · ${MODE_LABELS[state.mode]}</span>
            </div>
            <div class="drawer-topline-right">
              <button type="button" class="drawer-close drawer-close-x" data-close-drawer aria-label="关闭任务详情">${icon('x')}</button>
            </div>
          </div>
          <div class="drawer-title-row">
            ${traderAvatar(t.tr, 'avatar-lg')}
            <div class="drawer-title-copy">
              <div class="drawer-title-line"><h2>${esc(t.name)}</h2>${tagsHTML(t)}</div>
              ${t.en ? `<div class="drawer-title-en">${esc(t.en)}</div>` : ''}
              <div class="drawer-meta">
                <span class="trader-inline">${esc(traderName(t.tr))}</span>
                ${t.story || t.src==='wiki-feed' ? '' : `<span class="meta-item">${icon('target')}等级 ${t.lv}+</span>
                <span class="meta-item">${icon('shield')}LL${t.ll}</span>`}
                <span class="meta-item">${icon('map')}${esc(mapLabelOf(t))}</span>
                ${t.upd ? `<span class="meta-item">${icon('clock')}更新于 ${esc(t.upd)}</span>` : ''}
              </div>
            </div>
          </div>
          <div class="drawer-action-row">
          ${priorityButton(t)}
            <button type="button" class="drawer-done-btn ${st === 'done' ? 'is-done' : ''} ${st === 'failed' ? 'is-failed' : ''}" data-drawer-done ${st === 'failed' ? 'disabled' : ''} aria-pressed="${st === 'done'}">${icon(st === 'done' ? 'check' : 'target')}${st === 'done' ? '已完成 · 点击撤销' : '标记完成'}</button>
            <button type="button" class="track-btn ${tracked ? 'is-on' : ''}" data-track-id="${esc(t.id)}" aria-pressed="${tracked}" ${!canTrack ? 'disabled' : ''}>${icon('pin')}<span>${tracked ? '已接取' : '接取并追踪'}</span></button>
            <button type="button" class="ghost-btn" data-drawer-fail>${st === 'failed' ? '撤销失败标记' : '标记失败'}</button>
          </div>
        </header>
        <div class="drawer-scroll" id="drawer-scroll">
          ${t.story ? storyDetails(t) : `
          <div class="gate-card ${st}">
            <div class="gate-icon">${icon(gateIcon)}</div>
            <div class="gate-copy">
              <p class="gate-title">${esc(gateTitle)}</p>
              <div class="gate-desc">${esc(gateDesc)}</div>
              ${reasons.length ? `<div class="gate-reasons">${reasons.map(r => `<span class="gate-reason">${icon('lock')}${esc(r.text)}</span>`).join('')}</div>` : ''}
              ${warningsHTML}
              <div class="gate-map-note">${icon(nonraid ? 'box' : 'map')}${esc(mapNote)}</div>
            </div>
          </div>

          ${(t.intro || '').trim() ? `<details class="brief-more" open><summary>任务简报 ${icon('chevron', 'chevron')}</summary><div class="brief-text">${esc(t.intro.trim())}</div></details>` : ''}

          ${objectivesSectionHTML}

          <section class="drawer-section">
    <h3 class="drawer-section-title">${icon('lock')}接取条件 <span class="section-kicker">按前置任务判断，其他门槛游戏内确认</span></h3>
            <div class="req-block">${reqRows.join('')}</div>
            ${(missingReqWarnings.length || warnings.length) ? `<div class="gate-warning" style="margin-top:7px">${icon('info')}<span>${esc([...missingReqWarnings.map(n => `前置「${n}」缺失数据`), ...warnings].join('；'))}</span></div>` : ''}
          </section>

          <section class="drawer-section">
            <h3 class="drawer-section-title">${icon('key')}钥匙与物品 <span class="section-kicker">Wiki 物品清单 + 结构化需求</span></h3>
            ${keyRows.length ? `<h4 class="drawer-section-title" style="font-size:12px;margin-top:4px">钥匙需求 <span class="count">${keyRows.length}</span></h4><div class="item-grid">${keyRows.join('')}</div>` : ''}
            ${bringRows.length ? `<h4 class="drawer-section-title" style="font-size:12px;margin-top:14px">带入战局 <span class="count">${bringRows.length}</span></h4><div class="item-grid">${bringRows.join('')}</div>` : ''}
            ${collectRows.length ? `<h4 class="drawer-section-title" style="font-size:12px;margin-top:14px">找到并带出 / 上交 <span class="count">${collectRows.length}</span></h4><div class="item-grid">${collectRows.join('')}</div>` : ''}
            ${startRows.length ? `<h4 class="drawer-section-title" style="font-size:12px;margin-top:14px">接取即送 <span class="count">${startRows.length}</span></h4><div class="item-grid">${startRows.join('')}</div>` : ''}
            ${!keyRows.length && !bringRows.length && !collectRows.length && !startRows.length ? `<div class="pack-empty">${icon('box')}这个任务没有额外的钥匙或物品需求。</div>` : ''}
            ${useRows.length ? `<details class="more-box" style="margin-top:12px" ${useRows.length <= 6 ? 'open' : ''}><summary>${icon('list')}适用 / 需要物品 <span class="tag">${useRows.length} 项</span>${icon('chevron', 'chevron')}</summary><div class="more-box-inner"><div class="item-grid">${useRows.join('')}</div></div></details>` : ''}
          </section>

          <section class="drawer-section">
            <h3 class="drawer-section-title">${icon('gift')}任务奖励</h3>
            ${rewardHTML}
          </section>

          ${failRows ? `<section class="drawer-section"><h3 class="drawer-section-title">${icon('alert')}潜在冲突 / 失败条件</h3>${failRows}</section>` : ''}

          ${(t.quote || '').trim() ? `<details class="more-box" style="margin-bottom:18px"><summary>${icon('list')}任务完成对话${icon('chevron', 'chevron')}</summary><div class="more-box-inner"><div class="brief-text">${esc(t.quote.trim())}</div></div></details>` : ''}

          ${t.img ? `<details class="more-box" style="margin-bottom:18px"><summary>${icon('map')}Wiki 攻略图 / 配图${icon('chevron', 'chevron')}</summary><div class="more-box-inner"><img class="guide-image" src="${esc(t.img)}" alt="${esc(t.name)} 的 Wiki 配图" loading="lazy" onerror="this.remove()"></div></details>` : ''}

          `}
          <div class="wiki-panel">
            ${icon('external')}
            <div class="wiki-panel-copy"><strong>查看完整 Wiki 攻略</strong><span>包含地图点位、任务攻略图与玩家评论，详情以 Wiki 原页为准。</span></div>
            <a class="secondary-btn" href="${esc(t.wiki)}" target="_blank" rel="noopener noreferrer">打开 Wiki ${icon('external')}</a>
          </div>
          <p class="drawer-foot-note">任务名称、目标、对话与 Wiki 物品清单来自 eftarkov.com。前置、门槛、失败条件与地图级目标由 Tarkov.dev 社区数据库补全。数据会随游戏版本变动，请以游戏内任务日志为准。</p>
        </div>
      </aside>`;
    const scroller = $('#drawer-scroll');
    if (scroller) scroller.scrollTop = ui.drawerScroll || 0;
    document.body.classList.add('drawer-open');
  }

  /* ------------------------------------------------------------------------
     Toasts, Profile modal, import / export
     ------------------------------------------------------------------------ */
  function showToast(message, opts = {}) {
    const root = $('#toast-root');
    if (!root) return;
    const el = document.createElement('div');
    el.className = 'toast ' + (opts.type ? 'is-' + opts.type : '');
    el.innerHTML = `${opts.icon ? icon(opts.icon) : ''}<span class="toast-msg">${esc(message)}</span>${opts.actionLabel ? `<button type="button" class="toast-action" data-toast-action>${esc(opts.actionLabel)}</button>` : ''}<button type="button" class="toast-close" aria-label="关闭提示">${icon('x')}</button>`;
    while (root.children.length >= 3) root.firstElementChild.remove();
    root.appendChild(el);
    let closed = false;
    const close = () => { if (closed) return; closed = true; el.classList.add('leaving'); setTimeout(() => el.remove(), 190); };
    el.querySelector('.toast-close').addEventListener('click', close);
    const action = el.querySelector('[data-toast-action]');
    if (action && opts.onAction) action.addEventListener('click', () => { opts.onAction(); close(); });
    if (opts.duration !== 0) setTimeout(close, opts.duration || 4500);
  }

  const UPDATE_DISMISS_KEY = 'tarkov-tool-update-dismissed-v1';
  function updateVersionLabel(version) {
    const v = String(version || '').trim();
    return v ? 'v' + v.replace(/^v/i, '') : '';
  }
  function stopUpdatePolling() {
    if (ui.updatePollTimer) { clearInterval(ui.updatePollTimer); ui.updatePollTimer = null; }
  }
  function hideUpdateNotice() {
    const notice = $('#update-notice');
    if (notice) notice.hidden = true;
    stopUpdatePolling();
  }
  function showUpdateNotice(info) {
    const notice = $('#update-notice');
    if (!notice || !info) return;
    ui.updateInfo = info;
    ui.updateInstalling = false;
    const latest = $('#update-latest-version');
    if (latest) latest.textContent = updateVersionLabel(info.latestVersion);
    const current = $('#update-current-version');
    if (current) current.textContent = updateVersionLabel(info.currentVersion || (ui.helper && ui.helper.version));
    const published = $('#update-published');
    if (published) {
      const dt = info.publishedAt ? new Date(info.publishedAt) : null;
      published.textContent = dt && !Number.isNaN(dt.getTime()) ? '发布时间：' + dt.toLocaleString('zh-CN', { hour12: false }) : '';
    }
    const notes = $('#update-notes');
    if (notes) notes.textContent = String(info.releaseNotes || '').trim() || '这次更新没有填写更新说明。';
    const link = $('#update-release-link');
    if (link) {
      link.hidden = !info.releaseUrl;
      if (info.releaseUrl) link.href = info.releaseUrl;
    }
    document.querySelectorAll('[data-update-install]').forEach(b => {
      b.hidden = !info.canInstall;
      b.disabled = !info.canInstall;
    });
    document.querySelectorAll('[data-update-dismiss]').forEach(b => { b.disabled = false; });
    const progress = $('#update-progress'); if (progress) progress.hidden = true;
    const bar = $('#update-progress-bar'); if (bar) bar.style.width = '0%';
    const error = $('#update-error'); if (error) { error.hidden = true; error.textContent = ''; }
    notice.hidden = false;
  }
  function dismissUpdateNotice() {
    if (ui.updateInstalling) return;
    try { localStorage.removeItem(UPDATE_DISMISS_KEY); } catch (err) {}
    ui.updateSkippedVersion = ui.updateInfo && ui.updateInfo.latestVersion ? String(ui.updateInfo.latestVersion) : '';
    const label = updateVersionLabel(ui.updateInfo && ui.updateInfo.latestVersion);
    hideUpdateNotice();
    const result = $('[data-update-check-result]');
    if (result) { result.hidden = false; result.textContent = '本次运行暂不更新 ' + label + '，下次启动会再次提醒。'; }
  }
  async function checkForUpdates(manual) {
    if (ui.updateChecking) return;
    ui.updateChecking = true;
    const result = manual ? $('[data-update-check-result]') : null;
    if (result) { result.hidden = false; result.textContent = '正在检查 GitHub Releases…'; }
    try {
      const res = await fetch('/api/update/check', { cache: 'no-store' });
      const data = await res.json();
      if (!data || !data.ok) {
        if (result) result.textContent = '检查更新失败：' + ((data && data.error) || '无法连接 GitHub');
        return;
      }
      ui.updateInfo = data;
      if (data.updateAvailable) {
        if (result) result.textContent = '发现新版本 ' + updateVersionLabel(data.latestVersion) + '。';
        if (manual) { showUpdateNotice(data); return; }
        if (String(ui.updateSkippedVersion) !== String(data.latestVersion)) showUpdateNotice(data);
      } else if (result) {
        result.textContent = '已是最新版本 ' + updateVersionLabel(data.currentVersion) + '。';
      }
    } catch (err) {
      if (result) result.textContent = '检查更新失败：' + (err && err.message ? err.message : '网络错误');
    } finally {
      ui.updateChecking = false;
    }
  }
  function finishUpdateError(message) {
    stopUpdatePolling();
    ui.updateInstalling = false;
    document.querySelectorAll('[data-update-install]').forEach(b => { b.disabled = false; });
    document.querySelectorAll('[data-update-dismiss]').forEach(b => { b.disabled = false; });
    const progress = $('#update-progress'); if (progress) progress.hidden = true;
    const error = $('#update-error');
    if (error) { error.textContent = message || '更新失败，请稍后重试。'; error.hidden = false; }
  }
  function updateInstallProgress(data) {
    const state = String(data && data.state || '');
    if (state === 'error') { finishUpdateError(data && data.error); return; }
    const progress = $('#update-progress'), bar = $('#update-progress-bar'), text = $('#update-progress-text');
    if (!progress || !bar || !text) return;
    if (state !== 'downloading' && state !== 'ready' && state !== 'restarting') return;
    progress.hidden = false;
    const total = Number(data.totalBytes) || Number(data.assetSize) || 0;
    const received = Math.max(0, Number(data.receivedBytes) || 0);
    const pct = total > 0 ? Math.max(0, Math.min(100, Math.round(received * 100 / total))) : 0;
    bar.style.width = pct + '%';
    if (state === 'downloading') {
      const channel = String(data.installChannel || ui.updateInstallChannel || '');
      const routeText = channel === 'direct' ? '正在通过 GitHub 直接下载更新… ' : '正在通过镜像下载更新（无需科学上网）… ';
      text.textContent = routeText + pct + '%' + (total > 0 ? '（' + formatByteSize(received) + ' / ' + formatByteSize(total) + '）' : '');
    } else if (state === 'ready') {
      text.textContent = '更新已下载并通过校验，正在重启…';
    } else {
      text.textContent = '正在重启更新…';
    }
  }
  function startUpdatePolling() {
    stopUpdatePolling();
    ui.updatePollTimer = setInterval(async function () {
      try {
        const res = await fetch('/api/update/status', { cache: 'no-store' });
        const data = await res.json();
        updateInstallProgress(data);
        if (data.state === 'error') stopUpdatePolling();
      } catch (err) {
        // The old helper exits and closes its window after launching the updater.
        stopUpdatePolling();
        const text = $('#update-progress-text'); if (text) text.textContent = '正在重启更新…';
      }
    }, 500);
  }
  async function startUpdateInstall(channel) {
    if (ui.updateInstalling) return;
    const info = ui.updateInfo;
    if (!info) return;
    if (!info.canInstall) {
      if (info.releaseUrl) window.open(info.releaseUrl, '_blank', 'noopener,noreferrer');
      return;
    }
    const installChannel = channel === 'direct' ? 'direct' : 'mirror';
    ui.updateInstallChannel = installChannel;
    ui.updateInstalling = true;
    document.querySelectorAll('[data-update-dismiss]').forEach(b => { b.disabled = true; });
    document.querySelectorAll('[data-update-install]').forEach(b => { b.disabled = true; });
    const error = $('#update-error'); if (error) error.hidden = true;
    try {
      const res = await fetch('/api/update/install', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ channel: installChannel })
      });
      const data = await res.json();
      if (!data || !data.ok) throw new Error((data && data.error) || '无法开始更新');
      updateInstallProgress(data);
      if (data.state === 'error') return;
      startUpdatePolling();
    } catch (err) {
      finishUpdateError('更新失败：' + (err && err.message ? err.message : err));
    }
  }

  function openProfileModal(prefill) {
    ui.lastFocus = document.activeElement;
    ui.profilePrefill = prefill || null;
    ui.modal = 'profile';
    renderModal();
    const first = $('.modal-card .modal-close'); if (first) first.focus({ preventScroll: true });
  }
  function closeModal() {
    ui.profilePrefill = null;
    ui.modal = null;
    renderModal();
    if (ui.lastFocus && document.contains(ui.lastFocus)) ui.lastFocus.focus({ preventScroll: true });
    ui.lastFocus = null;
  }
  function renderHotkeyBindingHtml(action) {
    const binding = HOTKEY_BINDINGS[action];
    const hkMods = ui.helper && Number.isFinite(Number(ui.helper[binding.modsKey])) ? Number(ui.helper[binding.modsKey]) : binding.defaultMods;
    const hkVk = ui.helper && Number.isFinite(Number(ui.helper[binding.keyKey])) ? Number(ui.helper[binding.keyKey]) : binding.defaultVk;
    const options = HOTKEY_KEY_CHOICES.map(k => `<option value="${k.vk}"${k.vk === hkVk ? ' selected' : ''}>${esc(k.label)}</option>`).join('');
    const modifiers = [[2, 'Ctrl'], [1, 'Alt'], [4, 'Shift'], [8, 'Win']].map(item => `<label class="hotkey-mod"><input type="checkbox" data-hotkey-mod value="${item[0]}" ${hkMods & item[0] ? 'checked' : ''}><span>${item[1]}</span></label>`).join('');
    const warning = ui.helper && ui.helper[binding.okKey] === false ? '<span class="hotkey-bad">当前未注册</span>' : '';
    return `<div class="hotkey-binding" data-hotkey-binding="${action}">
      <div class="hotkey-binding-head"><span class="hotkey-binding-name">${esc(binding.label)}</span><kbd data-hotkey-current>${esc(hotkeyTextFor(action))}</kbd>${warning}</div>
      <p class="hotkey-desc">${esc(binding.description)}</p>
      <div class="hotkey-mod-row">${modifiers}</div>
      <div class="hotkey-key-row">
        <label class="hotkey-key-label">主键 <select data-hotkey-key-select>${options}</select></label>
        <button type="button" class="secondary-btn hotkey-save-btn" data-hotkey-save>保存快捷键</button>
        <button type="button" class="ghost-btn hotkey-default-btn" data-hotkey-default>恢复默认</button>
      </div>
      <p class="hotkey-error" data-hotkey-error role="alert" hidden></p>
    </div>`;
  }

  const defaultMouse = '1,0,0';
  function mouseButtons() {
    return (ui.helper?.mapMouseButtons || defaultMouse).split(',').map(Number);
  }

  function displayModeHtml() {
    return `<section class="display-mode-card" data-display-card>
      <label class="recovery-setting">
        <span><strong>4:3 自动拉伸</strong><small>游戏启动时切换主屏，退出游戏或工具时恢复。托盘运行也有效。</small></span>
        <input type="checkbox" role="switch" data-display-on disabled><i class="recovery-switch"></i>
      </label>
      <div class="display-fields">
        <label>游戏分辨率<select data-display-size disabled></select></label>
        <label>刷新率<select data-display-rate disabled></select></label>
        <button type="button" class="secondary-btn" data-display-save disabled>保存设置</button>
      </div>
      <div class="display-hint" data-display-note role="status">正在读取主显示器…</div>
      <div class="display-hint">游戏请选择无边框，显卡缩放选全屏。保存时若游戏已运行，将立即切换，屏幕可能短暂变黑。</div>
    </section>`;
  }

  function displayStatus(card,d) {
    const text = card.querySelector('[data-display-note]');
    text.textContent = (d.current ? '当前桌面 ' + d.current.replace('x',' × ').replace('@',' · ') + ' Hz　' : '') +
      (d.note || (d.enabled ? '等待游戏启动' : '已关闭'));
  }

  async function bindDisplayMode(card) {
    if (!card) return;
    const get = k=>card.querySelector('[data-display-'+k+']');
    const on=get('on'), size=get('size'), rate=get('rate'), save=get('save'), note=get('note');
    const request=async options=>{
      const response=await fetch('/api/display-mode',{cache:'no-store',...options});
      const result=await response.json();
      if(!response.ok || !result.ok)throw Error(result.error || '无法读取显示模式');
      return result.display;
    };
    try {
      const d=await request();
      if(!card.isConnected)return;
      const groups=new Map();
      for(const key of d.choices||[]) {
        if(!/^\d+x\d+@\d+$/.test(key))continue;
        const [res,hz]=key.split('@');
        if(!groups.has(res))groups.set(res,[]);
        groups.get(res).push(Number(hz));
      }
      if(!groups.size)throw Error('无法获取显示器支持的模式');
      const dims=s=>s.split('x').map(Number);
      const resolutions=Array.from(groups.keys()).sort((a,b)=>dims(b)[0]-dims(a)[0] || dims(b)[1]-dims(a)[1]);
      for(const res of resolutions){
        const [w,h]=dims(res);
        size.add(new Option(w+' × '+h+(w*3===h*4?'　4:3':''),res));
      }
      const [target,hz]=(d.target || '').split('@');
      const [desktop,refresh]=d.current.split('@');
      const preferred=resolutions.find(r=>dims(r)[0]*3===dims(r)[1]*4 && dims(r)[1]<=dims(desktop)[1]);
      size.value=groups.has(target)?target:(preferred || (groups.has(desktop)?desktop:resolutions[0]));
      function rates(value){
        const list=groups.get(size.value).sort((a,b)=>b-a);
        rate.replaceChildren(...list.map(n=>new Option(n+' Hz',String(n))));
        rate.value=String(list.includes(+value)?+value:list.includes(+refresh)?+refresh:list[0]);
      }
      rates(hz); on.checked=d.enabled;
      const busy=b=>{on.disabled=save.disabled=b;size.disabled=rate.disabled=b;};
      busy(false); displayStatus(card,d);
      let dirty=false;
      card.onchange=e=>{
        if(e.target===size)rates(rate.value);
        dirty=true;
        note.textContent='尚未保存，点击“保存设置”后生效';
      };
      card.refreshStatus=data=>{if(!dirty && !save.disabled)displayStatus(card,data);};
      save.onclick=async()=>{
        busy(true);
        try{
          const updated=await request({method:'POST',body:(on.checked?'':'off:')+size.value+'@'+rate.value});
          dirty=false;
          displayStatus(card,updated);
          showToast('显示设置已保存',{type:'success'});
        }catch(err){note.textContent=err.message;showToast(err.message,{type:'danger'});}
        finally{busy(false);}
      };
    }catch(err){note.textContent='无法读取主显示器，请在桌面工具中打开设置。';}
  }

  function circleScale() {
    return ui.raidMapOnly ? Math.min(1, Number(ui.helper?.display?.scale)||1) : 1;
  }

  function renderCloseSetting() {
    const mode = ui.helper?.closeMode || 'ask';
    return `<label class="recovery-setting close-setting">
      <span><strong>关闭窗口时</strong><small>${ui.helper?.trayAvailable === false ? '托盘图标不可用。双击程序文件可恢复窗口。请退出后使用安装包安装到当前用户目录。' : '关闭窗口后助手在托盘继续运行。单击右下角或 ∧ 中的金色准星恢复，右键可退出助手。'}</small></span>
      <select aria-label="关闭窗口时" data-close-mode ${helperAvailable() ? '' : 'disabled'}>
        ${[['ask','下次关闭时询问'],['tray','最小化到系统托盘'],['exit','直接退出']].map(([key,label]) =>
          `<option value="${key}" ${key===mode?'selected':''}>${label}</option>`).join('')}
      </select>
    </label>`;
  }
  async function saveCloseSetting(select) {
    select.disabled = true;
    try {
      const res = await fetch('/api/close-mode', {method:'POST', body:select.value});
      const data = await res.json();
      if (!res.ok || !data.ok) throw Error();
      ui.helper.closeMode = data.closeMode;
      showToast('关闭偏好已保存', {type:'success'});
    } catch {
      select.value = ui.helper?.closeMode || 'ask';
      showToast('保存失败，请检查桌面助手连接。', {type:'danger'});
    } finally { select.disabled = false; }
  }

  function renderRecoverySetting() {
    const on = ui.helper?.recoveryEnabled !== false;
    return `<label class="recovery-setting">
      <span><strong>服务器维护结束提醒</strong><small>离线恢复在线时，弹窗并播放一次系统提示音。工具最小化后仍可提醒。</small></span>
      <input type="checkbox" role="switch" aria-label="服务器维护结束提醒" data-recovery-toggle ${on ? 'checked' : ''} ${helperAvailable() ? '' : 'disabled'}>
      <span class="recovery-switch" aria-hidden="true"></span>
    </label>`;
  }
  async function saveRecoverySetting(input) {
    const enabled = input.checked;
    input.disabled = true;
    try {
      const res = await fetch('/api/recovery-alert', {method:'POST',body:enabled ? '1' : '0'});
      const data = await res.json();
      if (!res.ok || !data.ok) throw Error();
      ui.helper.recoveryEnabled = data.recoveryEnabled;
      input.checked = data.recoveryEnabled;
      showToast(enabled ? '已开启服务器维护结束提醒' : '已关闭服务器维护结束提醒', {type:'success'});
    } catch {
      input.checked = !enabled;
      showToast('提醒设置保存失败，请检查桌面助手连接。', {type:'danger'});
    } finally { input.disabled = false; }
  }

  function renderMouseSettings() {
    const buttons = mouseButtons();
    return `<details class="hotkey-settings" data-map-mouse>
      <summary>${icon('grip')}<span>地图鼠标操作</span><span class="hotkey-edit-hint">修改</span></summary>
      <div class="hotkey-settings-body">
        <p class="field-hint">定位和专注模式下，解锁鼠标后按住并拖动。圆边优先调整大小，可以复用地图内部的鼠标键。</p>
        ${['平移地图','移动窗口','调整专注模式圆边'].map((label,i) => `<label class="hotkey-key-label">${label}
          <select data-map-button>${['左键','中键','右键'].map((key,j) => `<option value="${j}" ${buttons[i] === j ? 'selected' : ''}>${key}</option>`).join('')}</select>
        </label>`).join('')}
        <p class="hotkey-error" role="alert" hidden></p>
        <div class="hotkey-key-row">
          <button type="button" class="secondary-btn" data-mouse-action="save">保存鼠标设置</button>
          <button type="button" class="ghost-btn" data-mouse-action="reset">恢复默认</button>
        </div>
      </div>
    </details>`;
  }

  async function checkMouseForm(block, action) {
    const inputs = Array.from(block.querySelectorAll('select'));
    const buttons = action === 'reset' ? defaultMouse.split(',') : inputs.map(el => el.value);
    const error = block.querySelector('[role=alert]');
    const conflict = buttons[0] === buttons[1];
    error.hidden = !conflict;
    error.textContent = conflict ? '平移地图与移动窗口冲突，请选择不同的鼠标键。' : '';
    block.querySelector('[data-mouse-action=save]').disabled = conflict;
    if (!action || conflict) return;
    const controls = block.querySelectorAll('button,select');
    controls.forEach(el => el.disabled = true);
    try {
      const res = await fetch('/api/map-mouse', {method:'POST', body:buttons.join(',')});
      const data = await res.json();
      if (!res.ok || !data.ok) throw Error();
      ui.helper.mapMouseButtons = data.mapMouseButtons;
      inputs.forEach((el,i) => el.value = buttons[i]);
      showToast('鼠标设置已生效', {type:'success'});
    } catch {
      error.hidden = false;
      error.textContent = '鼠标设置保存失败，请检查助手连接。';
    } finally { controls.forEach(el => el.disabled = false); }
  }

  function renderHotkeySettingsHtml() {
    return `<details class="hotkey-settings" data-hotkey-settings>
      <summary>${icon('clock')}<span>快捷键设置</span><span class="hotkey-edit-hint">修改</span></summary>
      <div class="hotkey-settings-body">
        ${renderHotkeyBindingHtml('lock')}
        ${renderHotkeyBindingHtml('mapOnly')}
        <p class="field-hint">全局快捷键：至少选 Ctrl、Alt 或 Win 之一，再搭配一个主键；F1–F12 可以单独使用。各快捷键不能相同，保存后立即生效。专注模式快捷键仅在定位模式下生效。关闭仓库标价的快捷键可在下方「仓库标价」中修改。</p>
      </div>
    </details>`;
  }

  const stashDefaults = { trader: '#1759B6', flea: '#BD293A' };
  function stashInk(hex) {
    const [r,g,b] = hex.slice(1).match(/../g).map(pair => {
      const x = parseInt(pair, 16) / 255;
      return x <= .04045 ? x / 12.92 : ((x + .055) / 1.055) ** 2.4;
    });
    return .2126*r + .7152*g + .0722*b > .179 ? '#000' : '#fff';
  }

  function renderStashSettingsHtml() {
    const row = (source, label, saved) => {
      const color = /^#[0-9a-f]{6}$/i.test(saved) ? saved : stashDefaults[source];
      return `<label class="stash-color-row">
        <span>${label}</span>
        <input type="color" aria-label="${label}底色" data-stash-color="${source}" value="${color}">
        <span class="stash-tag-preview" style="background-color:${color};color:${stashInk(color)}">28,500 ₽<small>${source==='trader'?'Skier':'跳蚤'}</small></span>
      </label>`;
    };
    return `<details class="hotkey-settings" data-stash-settings>
      <summary>${icon('clock')}<span>仓库标价</span><span class="hotkey-edit-hint">消失方式、底色与快捷键</span></summary>
      <div class="hotkey-settings-body">
        <div class="hotkey-binding">
          <div class="hotkey-binding-name">价格标签消失方式</div>
          <div class="hotkey-key-row" style="flex-wrap:wrap">
            <select aria-label="消失方式" data-stash-timed style="width:auto"><option value="0">按键关闭</option><option value="1" ${ui.helper?.stashTimed?'selected':''}>定时自动消失</option></select>
            <label style="font-size:12px"><input aria-label="显示秒数" type="number" min="1" max="600" step="1" required style="width:72px" data-stash-seconds value="${Number(ui.helper?.stashSeconds)||10}" ${ui.helper?.stashTimed?'':'disabled'}> 秒</label>
            <button class="secondary-btn" type="button" data-stash-time-save>保存方式</button>
          </div>
          <p class="hotkey-desc">可设 1–600 秒。新标签显示时重新计时，期间也可按快捷键提前关闭。</p>
        </div>
        <div class="hotkey-binding">
          <div class="hotkey-binding-name">价格标签底色</div>
          <p class="hotkey-desc">右下角显示出价最高的商人名或“跳蚤”。同价时显示跳蚤，无报价时用灰色。</p>
          ${row('trader', '商人价更高', ui.helper?.stashTraderColor)}
          ${row('flea', '跳蚤价更高', ui.helper?.stashFleaColor)}
          <div class="hotkey-key-row">
            <button type="button" class="secondary-btn" data-stash-save>保存颜色</button>
            <button type="button" class="ghost-btn" data-stash-reset>恢复默认颜色</button>
          </div>
        </div>
        ${renderHotkeyBindingHtml('stashPrice')}
        <p class="field-hint">至少选择 Ctrl、Alt 或 Win 之一并搭配主键，F1–F12 可单独使用。保存后立即生效。</p>
      </div>
    </details>`;
  }

  function previewStashColor(input) {
    const sample = input.closest('.stash-color-row').querySelector('.stash-tag-preview');
    sample.style.backgroundColor = input.value;
    sample.style.color = stashInk(input.value);
  }

  async function saveStashColors(reset) {
    const panel = $('[data-stash-settings]');
    if (!panel || !helperAvailable()) { showToast('请连接桌面助手后再保存颜色。', { type: 'danger' }); return; }
    const inputs = panel.querySelectorAll('[data-stash-color]');
    const controls = panel.querySelectorAll('[data-stash-save],[data-stash-reset],[data-stash-color]');
    const colors = {};
    inputs.forEach(input => { const k = input.dataset.stashColor; colors[k] = reset ? stashDefaults[k] : input.value; });
    controls.forEach(el => { el.disabled = true; });
    try {
      const res = await fetch('/api/stash-colors', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(colors) });
      const data = await res.json();
      if (!res.ok || !data.ok) throw new Error(data.error || '颜色保存失败');
      if (ui.helper) Object.assign(ui.helper, { stashTraderColor: data.stashTraderColor, stashFleaColor: data.stashFleaColor });
      inputs.forEach(input => { input.value = colors[input.dataset.stashColor]; previewStashColor(input); });
      showToast(reset ? '已恢复默认标价颜色' : '仓库标价颜色已更新', { type: 'success' });
    } catch (err) { showToast('未能保存颜色，请检查助手连接。', { type: 'danger' }); }
    finally { controls.forEach(el => { el.disabled = false; }); }
  }

  function renderUpdateSettingsHtml() {
    const version = updateVersionLabel(ui.helper && ui.helper.version) || '未知';
    return `<div class="update-settings">
      <div class="update-settings-head">
        <div><strong>版本更新</strong> · <span>当前版本 ${esc(version)}</span></div>
        <button type="button" class="secondary-btn" data-update-check>检查更新</button>
      </div>
      <p class="field-hint">启动时自动检查 GitHub Releases；发现新版本会提醒你选择“GitHub 直接更新”“镜像更新（无需科学上网）”或“暂不更新”。暂不更新只跳过本次运行，下次启动会再次提醒。更新包会校验 SHA-256，下载完成后自动重启。</p>
      <p class="update-check-result" data-update-check-result hidden></p>
    </div>`;
  }

  function renderPathSettingsHtml(kind) {
    const isLog = kind === 'log';
    const helper = ui.helper;
    const dir = helper && helper[isLog ? 'logPath' : 'screenshotDir'] ? String(helper[isLog ? 'logPath' : 'screenshotDir']) : '';
    const connected = !!helper;
    const exists = connected && !!dir && (isLog ? helper.logPathValid !== false : helper.screenshotDirExists !== false);
    const disabled = !connected;
    const stateText = !connected ? '未连接助手' : (exists ? '目录有效' : '目录不可用');
    const problem = isLog ? (helper && (helper.logPathProblem || helper.logError)) || '' : (helper && helper.screenshotDirProblem) || '';
    const resultClass = isLog ? 'log-dir-result' : 'screenshot-dir-result';
    const resultAttr = isLog ? 'data-log-dir-result' : 'data-screenshot-dir-result';
    const stateClass = isLog ? 'log-dir-state' : 'screenshot-dir-state';
    const label = isLog ? '游戏日志目录' : '游戏截图目录';
    const emptyText = isLog ? '尚未识别到游戏日志目录' : '尚未设置游戏截图目录';
    const hint = isLog
      ? '从本目录读取游戏日志并自动同步任务状态。'
      : '这里读取游戏内用截图按键保存的带坐标原图，用于战局定位；清空截图和定时清理也使用这个目录。';
    const hintMore = connected && !exists
      ? '当前路径不可用' + (problem ? '：' + esc(problem) : '') + '，请点“自动识别路径”或“更改路径”修复。'
      : '如果路径不对或文件夹被移动，可点“自动识别路径”或“更改路径”。';
    const autoAttr = isLog ? 'data-auto-log-dir' : 'data-auto-screenshot-dir';
    const selectAttr = isLog ? 'data-select-log-dir' : 'data-select-screenshot-dir';
    return `<div class="${isLog ? 'log-settings' : 'screenshot-settings'} screenshot-settings${connected && exists ? '' : (connected ? ' is-invalid' : '')}" data-path-card="${kind}">
      <div class="screenshot-settings-head">
        <div><strong>${label}</strong> · <span class="${stateClass}">${esc(stateText)}</span></div>
        <div class="path-settings-actions">
          <button type="button" class="secondary-btn" ${autoAttr} ${disabled ? 'disabled' : ''} title="自动扫描并识别${isLog ? '游戏日志' : '游戏截图'}保存位置">自动识别路径</button>
          <button type="button" class="secondary-btn" ${selectAttr} ${disabled ? 'disabled' : ''} title="打开目录选择窗口，重新设置${label}">更改路径</button>
        </div>
      </div>
      <div class="screenshot-dir-path ${isLog ? 'log-dir-path' : 'screenshot-dir-path'}">${esc(dir || emptyText)}</div>
      <p class="field-hint">${hint}${hintMore}</p>
      <p class="${resultClass} screenshot-dir-result" ${resultAttr} hidden></p>
    </div>`;
  }
  function renderScreenshotSettingsHtml() { return renderPathSettingsHtml('screenshot'); }
  function renderLogSettingsHtml() { return renderPathSettingsHtml('log'); }
  function priceDisplaySecondsLabel(milliseconds) {
    const seconds = Math.max(0, Number(milliseconds) || 0) / 1000;
    return String(Number(seconds.toFixed(2)));
  }
  function renderPriceDisplaySettingsHtml() {
    const helper = ui.helper;
    const connected = !!helper;
    const milliseconds = connected && Number.isFinite(Number(helper.priceDisplayMilliseconds)) ? Number(helper.priceDisplayMilliseconds) : 1000;
    const seconds = priceDisplaySecondsLabel(milliseconds);
    const disabled = connected ? '' : 'disabled';
    return `<div class="screenshot-settings price-display-settings">
      <div class="screenshot-settings-head">
        <div><strong>价格浮窗显示时间</strong> · <span data-price-display-current>${esc(seconds)} 秒</span></div>
        <button type="button" class="ghost-btn" data-reset-price-display ${disabled}>恢复默认 1 秒</button>
      </div>
      <div class="price-display-row">
        <label for="price-display-seconds">最终结果出现后停留</label>
        <span class="price-display-input"><input id="price-display-seconds" type="number" min="0.5" max="10" step="0.1" value="${esc(seconds)}" inputmode="decimal" ${disabled}><span>秒</span></span>
        <button type="button" class="secondary-btn" data-save-price-display ${disabled}>保存</button>
      </div>
      <p class="field-hint">范围 0.5–10 秒，默认 1 秒。只在最终价格或错误结果出现后计时；“查询中”不计时。保存后立即生效并写入本机配置。</p>
      <p class="price-display-result" data-price-display-result role="status" hidden></p>
    </div>`;
  }

  async function saveHotkeyFromForm(useDefault, action) {
    const bindingName = HOTKEY_BINDINGS[action] ? action : 'lock';
    const binding = HOTKEY_BINDINGS[bindingName];
    const settings = $(bindingName === 'stashPrice' ? '[data-stash-settings]' : '[data-hotkey-settings]');
    const block = settings && settings.querySelector('[data-hotkey-binding="' + bindingName + '"]');
    if (!block) return;
    const errEl = block.querySelector('[data-hotkey-error]');
    const select = block.querySelector('[data-hotkey-key-select]');
    let modifiers = binding.defaultMods;
    let vk = binding.defaultVk;
    if (!useDefault) {
      modifiers = 0;
      Array.from(block.querySelectorAll('[data-hotkey-mod]')).forEach(el => { if (el.checked) modifiers |= Number(el.value); });
      vk = Number(select && select.value);
    }
    const strongModifier = (modifiers & (1 | 2 | 8)) !== 0;
    const isFunctionKey = vk >= 112 && vk <= 123;
    if (!Number.isFinite(vk) || vk <= 0 || (!strongModifier && !isFunctionKey)) {
      const msg = '请至少勾选 Ctrl、Alt 或 Win 之一，再搭配一个主键；F1–F12 可以单独使用。';
      if (errEl) { errEl.hidden = false; errEl.textContent = msg; }
      showToast(msg, { type: 'danger', duration: 5500 });
      return;
    }
    if (!helperAvailable()) { showToast('桌面悬浮窗助手没有连接，无法保存快捷键。', { type: 'danger', duration: 5500 }); return; }
    const conflict = Object.entries(HOTKEY_BINDINGS).find(([name,b]) => name !== bindingName &&
      Number(ui.helper[b.modsKey] ?? b.defaultMods) === modifiers && Number(ui.helper[b.keyKey] ?? b.defaultVk) === vk);
    if (conflict) {
      const msg = `「${binding.label}」和「${conflict[1].label}」快捷键冲突，请更换组合。`;
      if (errEl) { errEl.hidden = false; errEl.textContent = msg; }
      showToast(msg, {type:'danger'});
      return;
    }
    const buttons = Array.from(block.querySelectorAll('[data-hotkey-save],[data-hotkey-default]'));
    buttons.forEach(btn => { btn.disabled = true; });
    if (errEl) { errEl.hidden = true; errEl.textContent = ''; }
    try {
      const res = await fetch('/api/hotkey', {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ action: bindingName, modifiers: modifiers, vk: vk })
      });
      const data = await res.json().catch(() => ({}));
      if (!res.ok || !data || !data.ok) {
        const msg = (data && data.error) || '快捷键保存失败。';
        if (errEl) { errEl.hidden = false; errEl.textContent = msg; }
        showToast(msg, { type: 'danger', duration: 7000 });
        return;
      }
      if (ui.helper) {
        Object.keys(HOTKEY_BINDINGS).forEach(name => {
          const b = HOTKEY_BINDINGS[name];
          if (data[b.textKey] != null) ui.helper[b.textKey] = data[b.textKey];
          if (data[b.modsKey] != null) ui.helper[b.modsKey] = Number(data[b.modsKey]);
          if (data[b.keyKey] != null) ui.helper[b.keyKey] = Number(data[b.keyKey]);
          if (data[b.okKey] != null) ui.helper[b.okKey] = data[b.okKey] !== false;
        });
      }
      if (useDefault) {
        Array.from(block.querySelectorAll('[data-hotkey-mod]')).forEach(el => { el.checked = (modifiers & Number(el.value)) !== 0; });
        if (select) select.value = String(vk);
      }
      const currentEl = block.querySelector('[data-hotkey-current]');
      if (currentEl) currentEl.textContent = hotkeyTextFor(bindingName);
      const badEl = block.querySelector('.hotkey-bad');
      if (badEl) badEl.remove();
      updateHelperUI();
      showToast('“' + binding.label + '”快捷键已改为 ' + hotkeyTextFor(bindingName) + '，立即生效。', { type: 'success', duration: 4800 });
      refreshHelperStatus();
    } catch (err) {
      const msg = '快捷键保存失败：' + err.message;
      if (errEl) { errEl.hidden = false; errEl.textContent = msg; }
      showToast(msg, { type: 'danger', duration: 7000 });
    } finally {
      buttons.forEach(btn => { btn.disabled = false; });
    }
  }

  function renderShotBatchesModal(root) {
    const shotBatches = ui.helper && Array.isArray(ui.helper.shotBatches) ? ui.helper.shotBatches : [];
    const rows = shotBatches.map((b, i) => {
      const count = Math.max(0, Number(b.count) || 0);
      const ordinal = i === 0 ? '最新' : ('第 ' + (i + 1) + ' 批');
      return `<button type="button" class="shot-batch-row${i === 0 ? ' is-latest' : ''}" data-reread-batch="${esc(b.id)}" title="重新识别这一批 ${count} 张截图">
        <span class="shot-batch-badge">${ordinal}</span>
        <span class="shot-batch-main"><strong>${esc(b.at || '')}</strong><small>${count} 张截图 · 只读取，不删除或移动</small></span>
        <span class="shot-batch-action">重读 ${icon('refresh')}</span>
      </button>`;
    }).join('');
    root.innerHTML = `<div class="modal-backdrop">
      <div class="modal-card shot-batch-modal" role="dialog" aria-modal="true" aria-label="重读截图批次">
        <div class="modal-head">
          <div>
            <p class="eyebrow">SCREENSHOT BATCHES</p>
            <h2>重读截图批次</h2>
            <p>保留最近 3 次“开始截图 → 停止截图”产生的截图。选择一批只会重新识别，不会自动保存到档案。</p>
          </div>
          <button type="button" class="modal-close" data-close-modal aria-label="关闭截图批次窗口">${icon('x')}</button>
        </div>
        <div class="modal-body">
          ${rows ? `<div class="shot-batch-list">${rows}</div>` : `<div class="modal-note">${icon('info')}<span>还没有保留的截图批次。</span></div>`}
          <div class="modal-note">${icon('info')}<span>重读后会再次弹出“行动档案与数据”确认窗口；确认无误后请点“保存档案”，写入档案前不会生效。</span></div>
        </div>
        <div class="modal-foot">
          <button type="button" class="ghost-btn" data-close-modal>取消</button>
        </div>
      </div>
    </div>`;
    document.body.classList.add('modal-open');
  }

  function tutorialImageUri(key) {
    const images = window.__TUTORIAL_IMAGES__ || {};
    return images && images[key] ? String(images[key]) : '';
  }

  function setTutorialIndex(index) {
    ui.tutorialIndex = clamp(Math.round(Number(index) || 0), 0, TUTORIAL_TOPICS.length - 1);
    renderModal();
    const active = $('.tutorial-nav-item[aria-current="true"]');
    if (active) {
      active.closest('.modal-backdrop').classList.add('tutorial-paging');
      active.focus({ preventScroll: true });
      active.scrollIntoView({ block: 'nearest', inline: 'nearest' });
    }
  }

  function openTutorialModal() {
    ui.lastFocus = document.activeElement;
    ui.tutorialIndex = 0;
    ui.modal = 'tutorial';
    renderModal();
    const first = $('.tutorial-modal .modal-close');
    if (first) first.focus({ preventScroll: true });
  }

  function renderTutorialModal(root) {
    const total = TUTORIAL_TOPICS.length;
    const index = clamp(Math.round(Number(ui.tutorialIndex) || 0), 0, total - 1);
    ui.tutorialIndex = index;
    const topic = TUTORIAL_TOPICS[index];
    const nextTopic = TUTORIAL_TOPICS[index + 1] || null;
    const pad2 = n => String(n).padStart(2, '0');
    const navHtml = TUTORIAL_TOPICS.map((item, i) => `<button type="button" class="tutorial-nav-item" data-tutorial-topic="${esc(item.id)}" aria-current="${i === index ? 'true' : 'false'}" title="${esc(item.nav)}">
        <span class="tutorial-nav-num">${pad2(i + 1)}</span>
        <span class="tutorial-nav-icon">${icon(item.icon)}</span>
        <span class="tutorial-nav-label">${esc(item.nav)}</span>
      </button>`).join('');
    const [pan, move, rim] = mouseButtons().map(n => ['左键','中键','右键'][n]);
    const keys = { pan, move, rim, lock:hotkeyTextFor('lock'), mapOnly:hotkeyTextFor('mapOnly'), stashPrice:hotkeyTextFor('stashPrice') };
    const instructions = text => esc(text.replace(/\{(pan|move|rim|lock|mapOnly|stashPrice)\}/g, (_,key) => keys[key]));
    const gallery = topic.gallery || [{ image: topic.image, alt: topic.imageAlt, caption: topic.caption }];
    const figuresAt = step => gallery.filter(item => (item.after || 0) === step).map(item => {
      const imageUri = tutorialImageUri(item.image);
      const src = imageUri || '../assets/tutorial/' + item.image + '.webp';
      return `<figure class="tutorial-figure">
        <button type="button" class="tutorial-zoom" title="点击放大" aria-label="放大配图，${esc(item.alt)}">
          <img src="${esc(src)}" alt="${esc(item.alt)}" draggable="false">
        </button>
        <figcaption>${icon('camera')}<span>${esc(item.caption)}</span></figcaption></figure>`;
    }).join('');
    const stepsHtml = topic.steps.map((step, i) => `<div class="tutorial-step">
        <span class="tutorial-step-num">${i + 1}</span>
        <div class="tutorial-step-copy"><strong>${esc(step.title)}</strong><p>${instructions(step.text)}</p></div>
      </div>${figuresAt(i+1)}`).join('');
    root.innerHTML = `<div class="modal-backdrop">
      <div class="modal-card tutorial-modal" role="dialog" aria-modal="true" aria-labelledby="tutorial-title">
        <div class="modal-head">
          <div>
            <p class="eyebrow">FIELD MANUAL · TUTORIAL</p>
            <h2 id="tutorial-title">使用教程</h2>
            <p>选择目录查看操作步骤。点击配图可放大，再点一次或按 Esc 返回。</p>
          </div>
          <button type="button" class="modal-close" data-close-modal aria-label="关闭使用教程">${icon('x')}</button>
        </div>
        <div class="modal-body tutorial-layout">
          <nav class="tutorial-nav" aria-label="教程目录">
            <p class="tutorial-nav-title"><span>功能目录</span><small>${total} 节 · 随时可回看</small></p>
            ${navHtml}
            <p class="tutorial-nav-note">点左侧目录切换小节，右栏可上下滚动。<br>按 Esc 或右上角 × 可关闭教程。</p>
          </nav>
          <article class="tutorial-pane" aria-labelledby="tutorial-topic-title">
            <p class="tutorial-kicker">${pad2(index + 1)} / ${pad2(total)} · ${esc(topic.nav)}</p>
            <h3 id="tutorial-topic-title">${esc(topic.title)}</h3>
            <p class="tutorial-intro">${esc(topic.intro)}</p>
            ${figuresAt(0)}
            <div class="tutorial-steps">${stepsHtml}</div>
            <div class="tutorial-tip">${icon('info')}<span><strong>提示：</strong>${instructions(topic.tip)}</span></div>
          </article>
        </div>
        <div class="modal-foot tutorial-foot">
          <span class="tutorial-progress">${pad2(index + 1)} / ${pad2(total)}</span>
          <button type="button" class="ghost-btn" data-tutorial-prev ${index === 0 ? 'disabled' : ''}>${icon('arrowLeft')}上一节</button>
          <button type="button" class="primary-btn" data-tutorial-next ${nextTopic ? 'title="下一节：' + esc(nextTopic.nav) + '"' : ''}>${nextTopic ? '下一节' : '完成教程'}${icon(nextTopic ? 'chevronRight' : 'check')}</button>
        </div>
      </div>
    </div>`;
    document.body.classList.add('modal-open');
  }

  function renderModal() {
    const root = $('#modal-root');
    if (!root) return;
    if (!ui.modal) {
      root.innerHTML = '';
      if (!ui.drawerId) document.body.classList.remove('modal-open');
      return;
    }
    if (ui.modal === 'tutorial') { renderTutorialModal(root); return; }
    if (ui.modal === 'pathCheck') { renderPathCheckModal(root); return; }
    if (ui.modal === 'shotBatches') { renderShotBatchesModal(root); return; }
    const mode = currentMode();
    const hotkeySettingsHtml = renderHotkeySettingsHtml();
    const priceDisplaySettingsHtml = renderPriceDisplaySettingsHtml();
    const screenshotSettingsHtml = renderScreenshotSettingsHtml();
    const logSettingsHtml = renderLogSettingsHtml();
    const updateSettingsHtml = renderUpdateSettingsHtml();
    root.innerHTML = `<div class="modal-backdrop">
      <div class="modal-card profile-modal" role="dialog" aria-modal="true" aria-label="设置与进度">
        <div class="modal-head">
          <div>
            <p class="eyebrow">TOOL SETTINGS</p>
            <h2>设置与进度</h2>
            <p>快捷键、浮窗显示时间、路径、版本更新与进度备份。当前模式：${MODE_LABELS[mode]} · 共 ${DATA.meta.modes[mode]} 个任务</p>
          </div>
          <button type="button" class="modal-close" data-close-modal aria-label="关闭设置窗口">${icon('x')}</button>
        </div>
          <div class="modal-body">
            ${renderRecoverySetting()}
            <label class="recovery-setting raid-auto-setting">
              <span><strong>战局自动专注与锁定</strong><small>下次进局恢复上次的圆形地图位置和大小并锁定鼠标。离局解锁并返回常规界面。每次只切换一次，局内可用 ${esc(helperHotkeyText())} 解锁。关闭后沿用原定位模式。</small></span>
              <input type="checkbox" role="switch" data-raid-auto ${ui.helper?.raidAuto ? 'checked' : ''} ${helperAvailable() ? '' : 'disabled'}><i class="recovery-switch"></i>
            </label>
            ${displayModeHtml()}
            ${renderCloseSetting()}
            ${hotkeySettingsHtml}
            ${renderMouseSettings()}
            <div class="priority-setting"><label for="priority-color">${icon('target')} 专注任务标记颜色</label>
              <input id="priority-color" type="color" value="${state.priorityColor}">
              <button type="button" class="ghost-btn" data-reset-priority>恢复蓝色</button></div>
            <div class="priority-setting"><label for="story-color">${icon('target')} 主线任务标记颜色</label>
              <input id="story-color" type="color" value="${state.storyColor}">
              <button type="button" class="ghost-btn" data-reset-story>恢复红色</button></div>
            <div class="priority-setting"><label for="plot-color">${icon('target')} 剧情相关标记颜色</label>
              <input id="plot-color" type="color" value="${state.plotColor}">
              <button type="button" class="ghost-btn" data-reset-plot>恢复黄色</button></div>
            ${renderStashSettingsHtml()}
            ${priceDisplaySettingsHtml}
            ${screenshotSettingsHtml}
            ${logSettingsHtml}
            ${updateSettingsHtml}
            <div class="modal-note">${icon('info')}<span>任务状态由本地游戏日志自动同步：已完成、已接取 / 进行中、已失败。截图只用于战局定位和价格查询，不再用于识别任务。角色等级、阵营、商人等级与声望只作为任务资料，不再需要手动填写；“前置已满足”只按前置任务判断。</span></div>
            <div class="modal-divider"></div>
            <h3 class="modal-section-title">${icon('download')}进度备份与迁移</h3>
            <div class="backup-row">
              <button type="button" class="secondary-btn" data-export>${icon('download')}导出进度</button>
              <button type="button" class="secondary-btn" data-import>${icon('upload')}导入进度</button>
              <input type="file" id="import-file" accept="application/json,.json" class="sr-only" tabindex="-1">
              <button type="button" class="secondary-btn danger-btn" data-reset-mode>${icon('trash')}清除当前模式进度</button>
            </div>
            <p class="field-hint" style="margin-top:7px">导出文件包含 PVP / PVE 两份任务状态、携行勾选和日志同步记录，可用来备份或在另一台电脑恢复。</p>
            <div class="source-box">
              <b>数据说明：</b>任务名称、目标、文本与 Wiki 物品需求来自 <a href="https://www.eftarkov.com/" target="_blank" rel="noopener noreferrer">逃离塔科夫中文 Wiki</a>；前置、等级 / 商人门槛、失败条件与地图级目标由 <a href="https://tarkov.dev/" target="_blank" rel="noopener noreferrer">Tarkov.dev 社区数据库</a>补全。<br>
              页面生成于 ${esc(DATA.meta.generatedAt.slice(0, 10))}，PVP / PVE 各 ${DATA.meta.modes.pvp} / ${DATA.meta.modes.pve} 个任务。
            </div>
          </div>
          <div class="modal-foot">
            <button type="button" class="primary-btn" data-close-modal>关闭</button>
          </div>
      </div>
    </div>`;
    document.body.classList.add('modal-open');
    bindDisplayMode(root.querySelector('[data-display-card]'));
  }

  function exportProgress() {
    const payload = { app: 'tarkov-quest-ops', version: 1, exportedAt: new Date().toISOString(), data: exportableState() };
    try {
      const blob = new Blob([JSON.stringify(payload, null, 2)], { type: 'application/json' });
      const url = URL.createObjectURL(blob);
      const a = document.createElement('a');
      const d = new Date();
      a.href = url; a.download = `tarkov-quest-progress-${d.getFullYear()}${String(d.getMonth() + 1).padStart(2, '0')}${String(d.getDate()).padStart(2, '0')}.json`;
      document.body.appendChild(a); a.click(); a.remove();
      setTimeout(() => URL.revokeObjectURL(url), 1500);
      showToast('进度文件已导出', { type: 'success' });
    } catch (err) { showToast('导出失败：' + err.message, { type: 'danger' }); }
  }
  // Loading local state is intentionally forgiving. Import replaces both modes,
  // so validate the file before normalization can turn missing fields into blanks.
  function validateProgressBackup(parsed) {
    const record = value => value !== null && typeof value === 'object' && !Array.isArray(value);
    const fail = () => { throw new Error('不是有效的塔科夫工具进度备份，现有进度未更改。'); };
    if (!record(parsed) || (parsed.app != null && parsed.app !== 'tarkov-quest-ops')) fail();
    if (parsed.app && parsed.version != null && parsed.version !== 1) fail();
    const src = 'data' in parsed ? parsed.data : parsed;
    if (!record(src) || !record(src.done)) fail();
    const flags = obj => record(obj) && Object.values(obj).every(v => typeof v === 'boolean' || v === 0 || v === 1);
    if (!parsed.app && !record(src.profiles) && !(record(src.maps) && record(src.tracked))) fail();
    if (src.synced != null && !flags(src.synced)) fail();
    for (const mode of MODES) {
      for (const field of ['done', 'tracked', 'failed', 'deferred']) {
        if (field !== 'done' && !(field in src)) continue;
        if (!record(src[field]) || !flags(src[field][mode])) fail();
        const tasks = DATA.tasks[mode] || {};
        const ids = Object.keys(src[field][mode]).filter(id => src[field][mode][id]);
        if (ids.length && !ids.some(id => Object.prototype.hasOwnProperty.call(tasks, id))) fail();
      }
      if ('pack' in src && (!record(src.pack) || !record(src.pack[mode]) ||
          !Object.values(src.pack[mode]).every(flags))) fail();
    }
  }

  function handleImportFile(file) {
    if (!file) return;
    const reader = new FileReader();
    reader.onload = () => {
      try {
        const parsed = JSON.parse(String(reader.result));
        validateProgressBackup(parsed);
        const next = normalizeSavedState(parsed);
        const summary = MODES.map(m => MODE_LABELS[m] + ' 已完成 ' + Object.keys(next.done[m]).length + ' 项').join('，');
        if (!window.confirm(summary + '。导入会覆盖当前浏览器里保存的全部任务进度，确定继续吗？')) return;
        localStorage.setItem(STORAGE_KEY, JSON.stringify(exportableState(next)));
        window.location.reload();
      } catch (err) {
        showToast('导入失败：' + err.message, { type: 'danger', duration: 6000 });
      }
    };
    reader.readAsText(file, 'utf-8');
  }
  function resetCurrentMode() {
    const label = MODE_LABELS[state.mode];
    if (!window.confirm(`确定清除 ${label} 的全部完成 / 已接取 / 失败标记、暂不想做列表和携行勾选吗？另一模式的进度不会动。`)) return;
    state.done[state.mode] = {};
    state.tracked[state.mode] = {};
    state.failed[state.mode] = {};
    state.deferred[state.mode] = {};
    state.storyCurrent[state.mode] = {};
    state.storySteps[state.mode] = {};
    state.priority[state.mode] = {};
    state.pack[state.mode] = {};
    saveState(); recompute(); closeModal(); renderAll();
    showToast(`${label} 的任务进度已清除`, { type: 'success' });
  }

  /* ------------------------------------------------------------------------
     State mutations
     ------------------------------------------------------------------------ */
  function afterMutation(keepDrawerScroll = true) {
    if (ui.drawerId) {
      const sc = $('.drawer-scroll');
      if (sc) ui.drawerScroll = sc.scrollTop;
    }
    saveState(); recompute(); renderAll();
  }
  function toggleDone(id, forced) {
    if (!currentTasks()[id]) return;
    const mode = currentMode();
    const was = { done: isDone(id), tracked: state.tracked[currentMode()][id], failed: isFailed(id) };
    const next = typeof forced === 'boolean' ? forced : !was.done;
    if (next === was.done) return;
    if (next) {
      state.done[mode][id] = true;
      delete state.tracked[mode][id];
      delete state.failed[mode][id];
    } else {
      delete state.done[mode][id];
    }
    afterMutation();
    const t = currentTasks()[id];
    showToast(next ? `已完成：${t.name}` : `已恢复为未完成：${t.name}`, {
      type: next ? 'success' : undefined, actionLabel: '撤销',
      onAction: () => {
        // The toast can outlive a mode change or another edit to this task.
        if (!!state.done[mode][id] !== next || state.tracked[mode][id] || state.failed[mode][id]) return;
        if (next) {
          delete state.done[mode][id];
          if (was.tracked) state.tracked[mode][id] = was.tracked;
          if (was.failed) state.failed[mode][id] = true;
        } else state.done[mode][id] = true;
        afterMutation();
      }
    });
  }
  function toggleTracked(id) {
    if (!currentTasks()[id]) return;
    const st = statusOf(id);
    if (st === 'done' || st === 'failed') { showToast('已完成或已失败的任务不能加入本趟清单', { type: 'danger' }); return; }
    if (state.tracked[state.mode][id] === true) {
      delete state.tracked[state.mode][id];
      showToast(`已取消接取标记：${currentTasks()[id].name}`);
    } else {
      state.tracked[state.mode][id] = true;
      showToast(`已标记为已接取：${currentTasks()[id].name}`, { type: 'success' });
    }
    afterMutation();
  }
  function toggleFailed(id) {
    if (!currentTasks()[id]) return;
    const was = { done: isDone(id), tracked: state.tracked[currentMode()][id], failed: isFailed(id) };
    if (was.failed) {
      delete state.failed[state.mode][id];
    } else {
      state.failed[state.mode][id] = true;
      delete state.done[state.mode][id];
      delete state.tracked[state.mode][id];
    }
    afterMutation();
    showToast(was.failed ? `已撤销失败标记：${currentTasks()[id].name}` : `已标记失败：${currentTasks()[id].name}`, {
      actionLabel: '撤销',
      onAction: () => {
        if (was.failed) { state.failed[state.mode][id] = true; }
        else { delete state.failed[state.mode][id]; if (was.done) state.done[state.mode][id] = true; if (was.tracked) state.tracked[state.mode][id] = was.tracked; }
        afterMutation();
      }
    });
  }
  function togglePackCheck(packKey, checked) {
    const mapKey = currentMap();
    const pm = ensurePackMap(mapKey, true);
    if (checked) pm[packKey] = true; else delete pm[packKey];
    saveState();
    updatePackUIOnly();
  }
  function setPackSectionAll(sectionKey) {
    const mapKey = currentMap();
    const focus = getFocusTasks(mapKey);
    const model = buildPackModel(focus, mapKey);
    const rows = sectionKey === 'keys' ? model.keyRows : sectionKey === 'brings' ? model.bringRows : sectionKey === 'collects' ? model.collectRows : [];
    const pm = ensurePackMap(mapKey, true);
    rows.forEach(r => { pm[r.key] = true; });
    saveState(); updatePackUIOnly();
  }
  function setAllPack(checked) {
    const mapKey = currentMap();
    const focus = getFocusTasks(mapKey);
    const model = buildPackModel(focus, mapKey);
    const pm = ensurePackMap(mapKey, true);
    if (checked) {
      [...model.keyRows, ...model.bringRows, ...model.collectRows].forEach(r => { pm[r.key] = true; });
    } else {
      Object.keys(pm).forEach(k => delete pm[k]);
    }
    saveState(); updatePackUIOnly();
  }
  function resetFilters() {
    ui.filters = { status: 'all', trader: '', search: '', sort: 'smart', core: false, kappa: false, keys: false, items: false, mapOnly: false };
    ui.limit = 40;
    syncFilterControls();
    renderTaskList();
  }
  function syncFilterControls() {
    const f = ui.filters;
    const setVal = (sel, value) => { const el = $(sel); if (el) el.value = value; };
    setVal('#status-select', f.status); setVal('#trader-select', f.trader); setVal('#sort-select', f.sort); setVal('#search-input', f.search);
    const setChk = (sel, value) => { const el = $(sel); if (el) el.checked = !!value; };
    setChk('#filter-core', f.core); setChk('#filter-kappa', f.kappa); setChk('#filter-keys', f.keys); setChk('#filter-items', f.items); setChk('#filter-map', f.mapOnly);
  }

  /* ------------------------------------------------------------------------
     Wiki interactive maps
     ------------------------------------------------------------------------ */
  function defaultWikiMapId() {
    const byTaskMap = EFT_MAPS.maps.find(m => m.k && m.k === currentMap());
    const preferred = byTaskMap || EFT_MAPS.maps.find(m => m.k === 'customs') || EFT_MAPS.maps[0];
    return preferred ? preferred.id : '';
  }
  function ensureMapView() {
    if (!ui.mapView || !WIKI_MAP_BY_ID[ui.mapView.mapId]) {
      ui.mapView = { mapId: defaultWikiMapId(), floorKey: '', query: '', selectedId: null, scale: 1, panX: 0, panY: 0, autoFit: true, fitScale: 1 };
    }
    const map = WIKI_MAP_BY_ID[ui.mapView.mapId];
    if (map && map.floors.length && !map.floors.some(f => f.key === ui.mapView.floorKey)) {
      const first = map.floors.find(f => f.key === '1') || map.floors[0];
      ui.mapView.floorKey = first.key;
    }
    if (map) {
      const allCategories = mapCategoryRows(map).map(row => row.id);
      if (!Array.isArray(ui.mapView.categories)) ui.mapView.categories = allCategories;
      else ui.mapView.categories = ui.mapView.categories.filter(name => allCategories.includes(name));
    }
    return ui.mapView;
  }
  function resetMapViewForLiveLocation(mapId, floorKey) {
    // A new screenshot re-locates the player, but it must not wipe the user's
    // category filters while staying on the same map. Only the viewport and
    // selected floor/player position are refreshed here.
    const previous = ui.mapView;
    const keepCategories = previous && previous.mapId === mapId && Array.isArray(previous.categories)
      ? previous.categories.slice()
      : null;
    ui.mapView = { mapId: mapId, floorKey: floorKey || '', query: '', selectedId: null, scale: 1, panX: 0, panY: 0, autoFit: true, fitScale: 1 };
    if (keepCategories) ui.mapView.categories = keepCategories;
  }
  function loadMapLabelSelections() {
    const out = {};
    try {
      const raw = JSON.parse(localStorage.getItem(MAP_LABEL_STORAGE_KEY) || '{}');
      if (!raw || typeof raw !== 'object' || Array.isArray(raw)) return out;
      Object.keys(raw).forEach(mapId => {
        const map = WIKI_MAP_BY_ID[mapId];
        const chosen = raw[mapId];
        if (!map || !chosen || typeof chosen !== 'object' || Array.isArray(chosen)) return;
        const validIds = new Set(map.markers.map(m => String(m.id)));
        const kept = {};
        Object.keys(chosen).forEach(id => { if (chosen[id] && validIds.has(id)) kept[id] = true; });
        if (Object.keys(kept).length) out[mapId] = kept;
      });
    } catch (err) {}
    return out;
  }
  function saveMapLabelSelections() {
    try { localStorage.setItem(MAP_LABEL_STORAGE_KEY, JSON.stringify(ui.mapLabelSelections || {})); }
    catch (err) { console.warn('保存地图标签选择失败', err); }
  }
  function mapLabelChoiceSet(mapId) {
    if (!ui.mapLabelSelections[mapId]) ui.mapLabelSelections[mapId] = {};
    return ui.mapLabelSelections[mapId];
  }
  function isMapLabelChosen(mapId, markerId) {
    const chosen = ui.mapLabelSelections[mapId];
    return !!(chosen && chosen[String(markerId)]);
  }
  const MAP_BOSS_SPAWN_TYPES = new Set([
    'Glukhar', 'Knight', 'Partisan', 'Reshala', 'Tagilla', 'Sanitar', 'Killa', 'Kollontay',
    'Wedge', 'Shturman', 'Zryachiy', 'Kaban', 'Shadow of Tagilla', 'BOSS'
  ]);
  const MAP_SPAWN_FILTERS = [
    { id: 'spawn:scav', name: 'Scav出生点', match: v => /scav/i.test(v), title: '当前 Wiki 标注中的狙击手 Scav 出生点' },
    { id: 'spawn:pmc', name: 'PMC出生点', match: v => v === 'PMC', title: 'PMC 出生点' },
    { id: 'spawn:boss', name: 'BOSS出生点', match: v => MAP_BOSS_SPAWN_TYPES.has(v), title: 'Glukhar、Knight、Partisan、Reshala、Killa、Tagilla 等 BOSS 出生点' },
    { id: 'spawn:cultist', name: '邪教徒出生点', match: v => v.includes('邪教'), title: '邪教徒出生点' },
    { id: 'spawn:other', name: '其他敌人出生点', match: () => true, title: '游荡者、掠夺者、俄军、黑色军团等其他敌对武装出生点' }
  ];
  const MAP_LOOT_FILTER_META = {
    '塔科夫玩偶': { id: 'loot:dolls', name: '娃娃刷新点', title: '塔科夫玩偶与限定玩偶刷新点' },
    '情报文件夹': { id: 'loot:intel', name: '情报刷新点', title: '情报文件夹刷新点' },
    '金蛋': { id: 'loot:golden-egg', name: '金蛋刷新点', title: '金蛋刷新点' },
    '气体分析仪': { id: 'loot:gas-analyzer', name: '气体分析仪刷新点', title: '气体分析仪刷新点' }
  };
  const MAP_LOOT_FILTER_ORDER = ['loot:dolls', 'loot:intel', 'loot:golden-egg', 'loot:gas-analyzer'];
  function mapCategoryDetail(path) {
    const i = path.indexOf(' - ');
    return i >= 0 ? path.slice(i + 3).trim() : path;
  }
  function mapMarkerFilterInfo(m) {
    const path = String((m && m.c) || '').trim();
    const top = mapTopCategory(path);
    if (top === '出生点') {
      const detail = mapCategoryDetail(path);
      const def = MAP_SPAWN_FILTERS.find(f => f.match(detail)) || MAP_SPAWN_FILTERS[MAP_SPAWN_FILTERS.length - 1];
      return { id: def.id, name: def.name, group: 'spawn', title: def.title || def.name };
    }
    if (top === '物品刷新点' || top === '限定玩偶刷点') {
      const meta = top === '限定玩偶刷点'
        ? MAP_LOOT_FILTER_META['塔科夫玩偶']
        : (MAP_LOOT_FILTER_META[mapCategoryDetail(path)] || (() => {
            const detail = mapCategoryDetail(path);
            return { id: 'loot:item:' + detail, name: detail + '刷新点', title: detail + '刷新点' };
          })());
      return { id: meta.id, name: meta.name, group: 'high_loot', title: meta.title || meta.name };
    }
    return { id: top, name: top, group: '', title: top };
  }
  function mapMarkerFilterId(m) { return mapMarkerFilterInfo(m).id; }
  function mapViewMarkers(map, mv) {
    const floor = map.floors.find(f => f.key === mv.floorKey) || map.floors[0];
    const floorMarkers = map.markers.filter(m => m.f === floor.key || crossFloorMarker(m));
    const q = mv.query.trim().toLowerCase();
    const selectedCategories = Array.isArray(mv.categories) ? mv.categories : [];
    const currentTaskIds = ui.mapCurrentTasksOnly ? mapTrackedTaskIdSet(map) : null;
    const markers = floorMarkers.filter(m => {
      if (storyLinks(m).length && storyLinks(m).every(([id])=>isDeferred(id))) return false;
      if (currentTaskIds && storyLinks(m).length && !activeStoryLinks(m).length) return false;
      if (m.tid && isDeferred(m.tid)) return false;
      const topCategory = mapTopCategory(m.c);
      if (!selectedCategories.includes(mapMarkerFilterId(m))) return false;
      // “当前任务筛选”只收窄“任务相关”这一类，其他标注类型仍按各自勾选显示。
      if (currentTaskIds && topCategory === '任务相关' && (!m.tid || !currentTaskIds.has(String(m.tid)))) return false;
      if (!q) return true;
      return (storyLinks(m).map(([id])=>currentTasks()[id].name).join(' ') + ' ' + (m.t || '') + ' ' + (m.d || '') + ' ' + (m.c || '')).toLowerCase().includes(q);
    });
    return { floor: floor, floorMarkers: floorMarkers, markers: markers };
  }
  function mapTrackedTaskIdSet(map) {
    const ids = new Set();
    if (!map) return ids;
    map.markers.forEach(m => activeStoryLinks(m).forEach(([id]) => ids.add(id)));
    map.markers.forEach(m => { if (m.tid && mapTopCategory(m.c) === '任务相关' && isAccepted(m.tid)) ids.add(String(m.tid)); });
    return ids;
  }
  function mapTopCategory(path) {
    const value = String(path || '').trim();
    return value ? value.split(' - ')[0] : '其他';
  }
  function mapColor(value, fallback = '#e0a53e') {
    return /^#[0-9a-f]{3,8}$/i.test(String(value || '')) ? String(value) : fallback;
  }
  function mapCategoryRows(map) {
    const counts = new Map();
    map.markers.forEach(m => {
      const info = mapMarkerFilterInfo(m);
      let row = counts.get(info.id);
      if (!row) {
        row = { id: info.id, name: info.name, group: info.group, title: info.title || info.name, count: 0 };
        counts.set(info.id, row);
      }
      row.count++;
    });
    return Array.from(counts.values()).sort((a, b) => b.count - a.count || a.name.localeCompare(b.name, 'zh-Hans-CN'));
  }
  function mapCategoryTopRows(map, rows = mapCategoryRows(map)) {
    const regular = rows.filter(row => !row.group).map(row => ({ ...row, kind: 'leaf' }));
    const spawnOrder = id => {
      const i = MAP_SPAWN_FILTERS.findIndex(def => def.id === id);
      return i >= 0 ? i : MAP_SPAWN_FILTERS.length;
    };
    const spawnChildren = rows.filter(row => row.group === 'spawn').sort((a, b) => spawnOrder(a.id) - spawnOrder(b.id));
    const lootPriority = id => {
      const i = MAP_LOOT_FILTER_ORDER.indexOf(id);
      return i >= 0 ? i : MAP_LOOT_FILTER_ORDER.length;
    };
    const lootChildren = rows.filter(row => row.group === 'high_loot').sort((a, b) =>
      lootPriority(a.id) - lootPriority(b.id) || b.count - a.count || a.name.localeCompare(b.name, 'zh-Hans-CN'));
    const tops = regular.slice();
    if (spawnChildren.length) {
      tops.push({
        kind: 'spawn', id: 'group:spawn', name: '出生点',
        count: spawnChildren.reduce((sum, row) => sum + row.count, 0), children: spawnChildren
      });
    }
    if (lootChildren.length) {
      tops.push({
        kind: 'high_loot', id: 'group:high-loot', name: '物品刷新点',
        count: lootChildren.reduce((sum, row) => sum + row.count, 0), children: lootChildren
      });
    }
    return tops.sort((a, b) => b.count - a.count || a.name.localeCompare(b.name, 'zh-Hans-CN'));
  }
  function mapCategoryMenuHtml(map, mv) {
    const rows = mapCategoryRows(map);
    const chosen = Array.isArray(mv.categories) ? mv.categories : [];
    const chosenCount = rows.filter(row => chosen.includes(row.id)).length;
    const all = rows.length > 0 && chosenCount === rows.length;
    const currentFilterHtml = `<div class="map-category-subwrap">
    <label class="map-category-item map-category-subitem" title="只显示当前任务状态中已接取任务的标注">
          <input type="checkbox" id="map-current-tasks-filter" ${ui.mapCurrentTasksOnly ? 'checked' : ''}>
          <span>当前任务筛选</span><span class="map-category-count" id="map-current-tasks-count">${mapTrackedTaskIdSet(map).size} 个任务</span>
        </label>
        <p class="map-category-subhint">只过滤“任务相关”，其他已勾选类型照常显示</p>
      </div>`;
    const leafHtml = (row, extraClass = '') => `<label class="map-category-item${extraClass}" title="${esc(row.title || row.name)}">
        <input type="checkbox" data-map-category="${esc(row.id)}" ${chosen.includes(row.id) ? 'checked' : ''}>
        <span>${esc(row.name)}</span><span class="map-category-count">${row.count}</span>
      </label>`;
    let rowsHtml = '';
    let currentFilterPlaced = false;
    mapCategoryTopRows(map, rows).forEach(row => {
      if (row.kind === 'leaf') {
        rowsHtml += leafHtml(row);
        if(row.name==='剧情相关') rowsHtml+='<p class="map-category-subhint">主线目标与剧情解锁点的底色可在设置中分别调整</p>';
        if (row.name === '任务相关') { rowsHtml += currentFilterHtml; currentFilterPlaced = true; }
        return;
      }
      if (row.kind === 'spawn') {
        rowsHtml += `<div class="map-category-group-title"><span>出生点</span><span class="map-category-count">${row.count}</span></div>`;
        row.children.forEach(child => { rowsHtml += leafHtml(child, ' map-category-child'); });
        return;
      }
      if (row.kind === 'high_loot') {
        const groupChosen = row.children.filter(child => chosen.includes(child.id)).length;
        rowsHtml += `<div class="map-category-group-title"><span>物品刷新点</span><span class="map-category-count">${row.count}</span></div>`;
        rowsHtml += `<label class="map-category-item map-category-child map-category-subgroup" title="勾选 / 取消全部高级物资刷新点子类">
        <input type="checkbox" data-map-category-group="high_loot" ${groupChosen === row.children.length ? 'checked' : ''}>
        <span>高级物资刷新点</span><span class="map-category-count">${row.count}</span>
      </label>`;
        row.children.forEach(child => { rowsHtml += leafHtml(child, ' map-category-child map-category-deep'); });
      }
    });
    if (!currentFilterPlaced) rowsHtml += currentFilterHtml;
    return `<label class="map-category-item is-all" title="勾选 / 取消全部标注类型">
        <input type="checkbox" id="map-categories-all" ${all ? 'checked' : ''}>
        <span>全部标注</span><span class="map-category-count">${map.markers.length}</span>
      </label>
      <div class="map-category-sep"></div>` + rowsHtml;
  }
  function updateMapCategoryControls(map, mv) {
    const rows = mapCategoryRows(map);
    const chosen = Array.isArray(mv.categories) ? mv.categories : [];
    const chosenCount = rows.filter(row => chosen.includes(row.id)).length;
    document.querySelectorAll('input[data-map-category]').forEach(box => {
      box.checked = chosen.includes(box.dataset.mapCategory);
    });
    document.querySelectorAll('input[data-map-category-group]').forEach(box => {
      const children = rows.filter(row => row.group === box.dataset.mapCategoryGroup);
      const selected = children.filter(row => chosen.includes(row.id)).length;
      box.checked = children.length > 0 && selected === children.length;
      box.indeterminate = selected > 0 && selected < children.length;
    });
    const allBox = $('#map-categories-all');
    if (allBox) {
      allBox.checked = rows.length > 0 && chosenCount === rows.length;
      allBox.indeterminate = chosenCount > 0 && chosenCount < rows.length;
    }
    const currentBox = $('#map-current-tasks-filter');
    if (currentBox) currentBox.checked = !!ui.mapCurrentTasksOnly;
    const trackedOnMap = mapTrackedTaskIdSet(map).size;
    const currentCount = $('#map-current-tasks-count');
    if (currentCount) currentCount.textContent = trackedOnMap + ' 个任务';
    const details = document.querySelector('.map-category-filter');
    if (details) details.classList.toggle('has-current-tasks', !!ui.mapCurrentTasksOnly);
    const summary = $('#map-category-summary');
    if (summary) {
      if (ui.mapCurrentTasksOnly) summary.textContent = `当前任务筛选 · ${trackedOnMap} 个任务`;
      else if (rows.length > 0 && chosenCount === rows.length) summary.textContent = `全部标注（${map.markers.length}）`;
      else if (chosenCount === 0) summary.textContent = '未选标注类型';
      else summary.textContent = `已选 ${chosenCount} / ${rows.length} 类`;
    }
  }
  function updateMapCurrentTaskFilterNote(map, markers) {
    const note = $('#map-current-task-note');
    if (!note) return;
    const text = $('#map-current-task-note-text');
    if (!ui.mapCurrentTasksOnly) {
      note.hidden = true;
      if (text) text.textContent = '';
      return;
    }
    note.hidden = false;
    const taskCount = mapTrackedTaskIdSet(map).size;
    const taskMarkersShown = markers.filter(m => mapTopCategory(m.c) === '任务相关'||activeStoryLinks(m).length).length;
    let message;
    if (taskCount === 0) {
      const allTracked = Number(derived.trackedCount) || 0;
      message = allTracked > 0
      ? `当前任务筛选：当前模式已接取 ${allTracked} 个任务，但这张地图没有对应的“任务相关”标注。其他已勾选类型照常显示。`
      : '当前任务筛选：当前模式还没有已接取的任务。请在任务搜索里打开详情点“接取并追踪”。“任务相关”之外的已勾选类型照常显示。';
    } else if (taskMarkersShown === 0) {
      message = `当前任务筛选：已接取 ${taskCount} 个相关任务，但当前楼层、“任务相关”勾选或搜索条件下没有匹配标注。其他已勾选类型照常显示。`;
    } else {
      message = `当前任务筛选：当前地图已接取 ${taskCount} 个任务，当前楼层显示 ${taskMarkersShown} 个“任务相关”标注；其他已勾选类型照常显示。`;
    }
    if (text) text.textContent = message;
  }
  function mapLabelMarkers(map, mv) {
    // Evacuation-point names are merged into the “撤离点” category checkbox:
    // checking that category shows both the markers and their names.
    return mapViewMarkers(map, mv).markers.filter(m => m.f === mv.floorKey && m.lbl && mapTopCategory(m.c) !== '撤离点');
  }
  function updateMapLabelPanelState(map, mv) {
    const labels = mapLabelMarkers(map, mv);
    const chosen = ui.mapLabelSelections[mv.mapId] || {};
    let chosenCount = 0;
    labels.forEach(m => { if (chosen[String(m.id)]) chosenCount++; });
    const summary = $('#map-label-summary');
    if (summary) summary.textContent = `已勾选 ${chosenCount}/${labels.length}`;
    const master = $('#map-labels-toggle');
    if (master) {
      master.checked = labels.length > 0 && chosenCount === labels.length;
      master.indeterminate = chosenCount > 0 && chosenCount < labels.length;
      master.disabled = labels.length === 0;
    }
  }
  function renderMapLabelList() {
    const mv = ensureMapView();
    const map = WIKI_MAP_BY_ID[mv.mapId];
    const list = $('#map-label-list');
    if (!list || !map) return;
    const labels = mapLabelMarkers(map, mv).slice().sort((a, b) => {
      return String(a.t || '').localeCompare(String(b.t || ''), 'zh-Hans-CN')
        || String(a.c || '').localeCompare(String(b.c || ''), 'zh-Hans-CN');
    });
    if (!labels.length) {
      list.innerHTML = '<div class="map-label-empty">当前筛选下没有可单独勾选的标签。撤离点名称已合并到“标注类型 → 撤离点”：勾选撤离点会同时显示位置和名称。</div>';
    } else {
      const chosen = ui.mapLabelSelections[mv.mapId] || {};
      list.innerHTML = labels.map(m => {
        const checked = !!chosen[String(m.id)];
        const cat = mapTopCategory(m.c) || '其他';
        return `<label class="map-label-item${checked ? ' is-checked' : ''}" title="${esc(m.t || '未命名标签')} · ${esc(cat)}">
          <input type="checkbox" data-map-label-id="${esc(m.id)}" ${checked ? 'checked' : ''}>
          <span class="map-label-item-text">${esc(m.t || '未命名标签')}</span>
          <small>${esc(cat)}</small>
        </label>`;
      }).join('');
    }
    updateMapLabelPanelState(map, mv);
  }
  function cancelFocusListCollapse(key) {
    const timer = ui.listCollapseTimers[key];
    if (timer) {
      clearTimeout(timer);
      delete ui.listCollapseTimers[key];
    }
  }
  function scheduleFocusListCollapse(key, callback) {
    cancelFocusListCollapse(key);
    ui.listCollapseTimers[key] = setTimeout(function () {
      delete ui.listCollapseTimers[key];
      if (!document.body.classList.contains('raid-focus')) return;
      callback();
    }, FOCUS_LIST_AUTO_COLLAPSE_MS);
  }
  function clearFocusListCollapseTimers() {
    Object.keys(ui.listCollapseTimers).forEach(cancelFocusListCollapse);
  }
  function setMapLabelListOpen(open) {
    open = !!open;
    cancelFocusListCollapse('label');
    ui.mapLabelListOpen = open;
    const toggle = $('[data-map-label-list-toggle]');
    if (toggle) {
      toggle.setAttribute('aria-expanded', String(open));
      const chevron = toggle.querySelector('.map-label-chevron');
      if (chevron) chevron.innerHTML = icon(open ? 'chevron' : 'chevronRight');
    }
    const list = $('#map-label-list');
    if (!list) return;
    list.hidden = !open;
    if (open) renderMapLabelList();
  }
  function storyLinks(m) { return story.points[m.id] || []; }
  function activeStoryLinks(m) {
    return storyLinks(m).filter(([id,step]) => isAccepted(id) && !state.storySteps[state.mode][step] &&
      (state.storyCurrent[state.mode][step] || !currentTasks()[id].obj.some(o=>state.storyCurrent[state.mode][o.id])));
  }
  function crossFloorMarker(m) {
    return !!m.tid || storyLinks(m).length > 0 || ['剧情相关','出生点', '撤离点'].includes(mapTopCategory(m.c));
  }
  function mapFloorHints(map, floorKey) {
    const indexByFloor = new Map(map.floors.map((f, i) => [String(f.key), i]));
    const currentIndex = indexByFloor.has(String(floorKey)) ? indexByFloor.get(String(floorKey)) : 0;
    const hints = {};
    map.markers.forEach(m => {
      if (!crossFloorMarker(m)) return;
      const markerFloor = indexByFloor.get(String(m.f));
      if (markerFloor === undefined) return;
      if (markerFloor > currentIndex) hints[String(m.id)] = { up: true, down: false };
      else if (markerFloor < currentIndex) hints[String(m.id)] = { up: false, down: true };
    });
    return hints;
  }
  // Keep the original artwork and recolor only its neutral, light background.
  // Each icon keeps one cached variant, even while dragging the color picker.
  const priorityIcons = new Map();
  function priorityIcon(key, source, kind) {
    const color=state[kind+'Color'];
    const cacheKey=kind+':'+key;
    const cached = priorityIcons.get(cacheKey);
    if (cached?.color === color) return cached.url;
    const entry = { color, url: source };
    priorityIcons.set(cacheKey, entry);
    const image = new Image();
    image.onload = () => {
      if (priorityIcons.get(cacheKey) !== entry) return;
      const canvas = document.createElement('canvas');
      const w = canvas.width = image.naturalWidth, h = canvas.height = image.naturalHeight;
      const ctx = canvas.getContext('2d');
      ctx.drawImage(image, 0, 0);
      const frame = ctx.getImageData(0, 0, w, h), pixels = frame.data;
      const rgb = color.slice(1).match(/../g).map(n => parseInt(n, 16));
      const compass = key === 'quest_objective.png';
      for (let i = 0; i < pixels.length; i += 4) {
        if (!pixels[i + 3]) continue;
        const r = pixels[i], g = pixels[i+1], b = pixels[i+2];
        const low = Math.min(r,g,b), high = Math.max(r,g,b);
        if (low < 175 || high - low > 12) continue;
        // The dial occupies the inner 36 pixels of the 60 px compass.
        const x = ((i/4) % w + .5) / w - .5, y = (Math.floor(i/4/w) + .5) / h - .5;
        if (compass && x*x + y*y > .3*.3) continue;
        const shade = Math.min(1, (r+g+b) / (3 * (compass ? 235 : 255)));
        for (let c = 0; c < 3; c++) pixels[i+c] = rgb[c] * shade;
      }
      ctx.putImageData(frame, 0, 0);
      entry.url = canvas.toDataURL();
      document.querySelectorAll('#map-markers .is-'+kind+' img').forEach(el => {
        if (el.getAttribute('src') === source) el.src = entry.url;
      });
    };
    image.src = source;
    return source;
  }
  function mapMarkerHtml(m, selected, mv, floorHints, currentFloorKey) {
    const ty = m.ty || 'point';
    const source = m.ic && EFT_MAPS.icons ? EFT_MAPS.icons[m.ic] : '';
    const main=storyLinks(m).length>0;
    const plot=!main && mapTopCategory(m.c)==='剧情相关';
    const kind=main?'story':plot?'plot':isPriority(m.tid)?'priority':'';
    const markerImage = kind && source ? priorityIcon(m.ic,source,kind) : source;
    const currentFloor = String(m.f) === String(currentFloorKey);
    const isExit = mapTopCategory(m.c) === '撤离点';
    const label = isExit || (currentFloor && m.lbl && isMapLabelChosen(mv.mapId, m.id))
      ? `<span class="map-marker-name">${esc(m.t)}</span>` : '';
    const taskWiki = !!m.tid;
    const floorHint = floorHints ? floorHints[String(m.id)] : null;
    const hasUp = !!(floorHint && floorHint.up);
    const hasDown = !!(floorHint && floorHint.down);
    const arrowHtml = `${hasUp ? '<span class="map-marker-floor-arrow map-marker-floor-up" aria-hidden="true"></span>' : ''}${hasDown ? '<span class="map-marker-floor-arrow map-marker-floor-down" aria-hidden="true"></span>' : ''}`;
    const hintTitle = hasUp ? '位于上层' : (hasDown ? '位于下层' : '');
    const markerTitle = (main?'主线任务 · '+storyLinks(m).map(([id])=>currentTasks()[id].name).filter((n,i,a)=>a.indexOf(n)===i).join(' / ')+' · ':'') + m.t + (hintTitle ? ' · ' + hintTitle : '');
    return `<button type="button" class="map-marker map-marker-${esc(ty)}${isExit ? ' is-exit' : ''}${kind?' is-'+kind:''}${taskWiki ? ' map-marker-task-wiki' : ''}${hasUp ? ' has-floor-up' : ''}${hasDown ? ' has-floor-down' : ''}${selected ? ' is-selected' : ''}" data-map-marker="${esc(m.id)}"${taskWiki ? ' data-task-wiki-link="1"' : ''} style="left:${Number(m.x) || 0}px;top:${Number(m.y) || 0}px;--map-marker-color:${mapColor(m.col)}" title="${esc(markerTitle)}" aria-label="${esc(markerTitle)}">${markerImage ? `<img class="map-marker-icon" src="${esc(markerImage)}" alt="">` : '<span class="map-marker-dot"></span>'}${arrowHtml}${label}</button>`;
  }
  function mapMarkerDetailHtml(map, floor, marker) {
    if (!marker) {
      return `<div class="map-marker-empty">${icon('target')}<span>点击任务标记打开任务 Wiki；点击其他标记查看类型、说明和 Wiki 链接。</span></div>`;
    }
    const links = [];
    if (marker.tid) links.push(`<a href="https://www.eftarkov.com/task/${esc(marker.tid)}" target="_blank" rel="noopener noreferrer">任务攻略 ${icon('external')}</a>`);
    if (marker.kid) links.push(`<a href="https://www.eftarkov.com/item/${esc(marker.kid)}" target="_blank" rel="noopener noreferrer">关联钥匙 ${icon('external')}</a>`);
    links.push(`<a href="${esc(map.page)}?marker=${encodeURIComponent(marker.id)}" target="_blank" rel="noopener noreferrer">Wiki 定位 ${icon('external')}</a>`);
    return `<div class="map-detail-kicker">${esc(marker.c || '地图标注')} · ${esc(floor.name)}</div>
      <h3>${esc(marker.t || '未命名标注')}</h3>
      ${marker.d ? `<p>${esc(marker.d)}</p>` : ''}
      <div class="map-detail-links">${links.join('')}</div>`;
  }
  function mapLocatorWorldPoint(locator, gx, gz) {
    if (!locator) return null;
    const ax = Number.isFinite(Number(locator.xFromX)) ? Number(locator.xFromX) : Number(locator.scaleX || 0);
    const az = Number.isFinite(Number(locator.xFromZ)) ? Number(locator.xFromZ) : 0;
    const bx = Number.isFinite(Number(locator.yFromX)) ? Number(locator.yFromX) : 0;
    const bz = Number.isFinite(Number(locator.yFromZ)) ? Number(locator.yFromZ) : Number(locator.scaleZ || 0);
    let cx = 0, cy = 0;
    const points = Array.isArray(locator.correctionPoints) ? locator.correctionPoints : [];
    if (points.length) {
      const power = Math.max(1, Number(locator.correctionPower || 2));
      const radiusRaw = Number(locator.correctionRadius);
      const radius = Number.isFinite(radiusRaw) && radiusRaw > 0 ? radiusRaw : Infinity;
      let total = 0, sx = 0, sy = 0, exact = false;
      for (const point of points) {
        const px = Number(point.x), pz = Number(point.z), dx = Number(point.dx || 0), dy = Number(point.dy || 0);
        if (![px, pz, dx, dy].every(Number.isFinite)) continue;
        const distance = Math.hypot(gx - px, gz - pz);
        if (distance < 0.05) { cx = dx; cy = dy; exact = true; break; }
        if (distance > radius) continue;
        const weight = 1 / Math.pow(Math.max(distance, 0.05), power);
        total += weight; sx += dx * weight; sy += dy * weight;
      }
      if (!exact && total > 0) { cx = sx / total; cy = sy / total; }
    }
    return {
      x: Number(locator.originX || 0) + gx * ax + gz * az + cx,
      y: Number(locator.originY || 0) + gx * bx + gz * bz + cy
    };
  }
  function mapFloorFromHeight(locator, map, gameY, gameX, gameZ) {
    const floorKeys = new Set(map.floors.map(f => String(f.key)));
    const gx = Number(gameX), gz = Number(gameZ), gy = Number(gameY);
    const matchesFloorZone = (zone) => {
      let inXZ = true;
      if (Array.isArray(zone.points) && zone.points.length >= 3) {
        let inside = false, onBoundary = false;
        const boundaryEpsilon = Math.max(0.01, Number(zone.boundaryEpsilon || 0.35));
        for (let i = 0, j = zone.points.length - 1; i < zone.points.length; j = i++) {
          const xi = Number(zone.points[i][0]), zi = Number(zone.points[i][1]);
          const xj = Number(zone.points[j][0]), zj = Number(zone.points[j][1]);
          const vx = xi - xj, vz = zi - zj, wx = gx - xj, wz = gz - zj;
          const len2 = vx * vx + vz * vz;
          let t = len2 > 0 ? (wx * vx + wz * vz) / len2 : 0;
          t = Math.max(0, Math.min(1, t));
          const px = xj + t * vx, pz = zj + t * vz;
          if (Math.hypot(gx - px, gz - pz) <= boundaryEpsilon) { onBoundary = true; break; }
          const crosses = ((zi > gz) !== (zj > gz)) && (gx < (xj - xi) * (gz - zi) / ((zj - zi) || Number.EPSILON) + xi);
          if (crosses) inside = !inside;
        }
        inXZ = onBoundary || inside;
      } else {
        const inX = (zone.minX == null || gx >= Number(zone.minX)) && (zone.maxX == null || gx <= Number(zone.maxX));
        const inZ = (zone.minZ == null || gz >= Number(zone.minZ)) && (zone.maxZ == null || gz <= Number(zone.maxZ));
        inXZ = inX && inZ;
      }
      let inY = (zone.minY == null || gy >= Number(zone.minY)) && (zone.maxY == null || gy <= Number(zone.maxY));
      if (inY && zone.planeY && typeof zone.planeY === 'object') {
        const px = Number(zone.planeY.x || 0), pz = Number(zone.planeY.z || 0), pc = Number(zone.planeY.c || 0);
        const tolerance = Math.max(0, Number(zone.planeY.tolerance || 1));
        const expectedY = px * gx + pz * gz + pc;
        inY = Number.isFinite(expectedY) && Math.abs(gy - expectedY) <= tolerance;
      }
      return inXZ && inY && floorKeys.has(String(zone.floor));
    };
    for (const zone of (Array.isArray(locator.floorPriorityZones) ? locator.floorPriorityZones : [])) {
      if (matchesFloorZone(zone)) return String(zone.floor);
    }
    const samples = Array.isArray(locator.floorSamples) ? locator.floorSamples : [];
    const sampleRadius = Number(locator.floorSampleRadius || 0);
    const sampleYRadius = Number(locator.floorSampleYRadius || Infinity);
    if (samples.length && sampleRadius > 0) {
      let bestSample = null, bestScore = Infinity;
      for (const sample of samples) {
        const dx = gx - Number(sample.x), dz = gz - Number(sample.z), dy = Math.abs(gy - Number(sample.y));
        const horizontal = Math.hypot(dx, dz);
        if (horizontal > sampleRadius || dy > sampleYRadius || !floorKeys.has(String(sample.floor))) continue;
        const score = horizontal + dy * 5;
        if (score < bestScore) { bestScore = score; bestSample = sample; }
      }
      if (bestSample) return String(bestSample.floor);
    }
    for (const zone of (Array.isArray(locator.floorZones) ? locator.floorZones : [])) {
      if (matchesFloorZone(zone)) return String(zone.floor);
    }
    for (const band of (Array.isArray(locator.floorBands) ? locator.floorBands : [])) {
      if (gy <= Number(band.maxY) && floorKeys.has(String(band.floor))) return String(band.floor);
    }
    const fallback = String(locator.fallbackFloor || locator.floor || '1');
    return floorKeys.has(fallback) ? fallback : (String(map.floors[0]?.key || '1'));
  }
  function locateLiveMapFix(live) {
    const map = WIKI_MAP_BY_ID[live.mapId];
    if (!map) return { error: '没有找到这张截图对应的地图。' };
    if (!map.locator) return { map, error: '逃离塔科夫中文Wiki 暂时还没有「' + map.name + '」的截图坐标校准数据，所以只能切到地图，无法标出具体位置。', floorKey: null };
    const gx = Number(live.x), gy = Number(live.y), gz = Number(live.z);
    if (![gx, gy, gz].every(Number.isFinite)) return { map, error: '这张截图没有可用的坐标。', floorKey: null };
    const floorKey = mapFloorFromHeight(map.locator, map, gy, gx, gz);
    const floor = map.floors.find(f => f.key === floorKey) || map.floors[0];
    const point = mapLocatorWorldPoint(map.locator, gx, gz);
    if (!point || !floor) return { map, error: '坐标转换失败。', floorKey: floorKey };
    if (point.x < 0 || point.y < 0 || point.x > Number(floor.w) || point.y > Number(floor.h)) {
      return { map, floorKey: floorKey, error: '坐标已识别，但位置超出了「' + map.name + '」此楼层的 Wiki 地图范围。' };
    }
    const headingOffset = Number.isFinite(Number(map.locator.headingOffset)) ? Number(map.locator.headingOffset) : 0;
    return { map, floorKey, floor, x: point.x, y: point.y, heading: Number(live.heading || 0) + headingOffset };
  }
  function mapPlayerMarkerHtml(fix) {
    return `<div class="map-player" data-map-player style="left:${Number(fix.x) || 0}px;top:${Number(fix.y) || 0}px;--player-heading:${Number(fix.heading) || 0}deg" title="我的位置">
      <span class="map-player-pulse" aria-hidden="true"></span>
      <span class="map-player-direction" aria-hidden="true"><svg viewBox="0 0 32 32"><path d="M16 29 L8 16 L13 17 L13 7 L19 7 L19 17 L24 16 Z"/></svg></span>
      <span class="map-player-dot" aria-hidden="true"></span>
      <span class="map-player-label">我</span>
    </div>`;
  }
  function playerFixOnCurrentView(mv) {
    return !!(ui.playerFix && mv && ui.playerFix.mapId === mv.mapId && ui.playerFix.floorKey === mv.floorKey);
  }
  function renderMapPlayerStatus(map, floor) {
    const host = $('#map-player-status');
    if (!host) return;
    if (!playerFixOnCurrentView(ui.mapView)) { host.hidden = true; host.innerHTML = ''; return; }
    const fix = ui.playerFix;
    host.hidden = false;
    host.innerHTML = `<span class="map-player-live-dot" aria-hidden="true"></span><strong>当前位置：${esc(map.name)} · ${esc(floor.name)}</strong>${fix.capturedAt ? `<span class="map-player-status-meta">${esc(fix.capturedAt)}</span>` : ''}<span class="map-player-status-legend">绿色箭头 = 朝向</span><button type="button" class="ghost-btn map-locate-self-btn" data-map-locate-self>回到我的位置</button>`;
  }
  function focusMapOnPlayer() {
    const vp = $('#map-viewport'), mv = ensureMapView(), fix = ui.playerFix;
    if (!vp || !fix || fix.mapId !== mv.mapId || fix.floorKey !== mv.floorKey || !mv.fitScale) return;
    const target = Math.max(mv.fitScale, Math.min(0.9, Math.max(0.45, mv.fitScale * 2.1)));
    mv.scale = target;
    mv.panX = vp.clientWidth / 2 - fix.x * target;
    mv.panY = vp.clientHeight / 2 - fix.y * target;
    mv.autoFit = false;
    applyMapTransform();
  }

  function renderMapView(force = false) {
    const root = $('#maps-content');
    if (!root) return;
    if (state.tab !== 'maps') { ui.mapRenderedKey = ''; return; }
    if (!EFT_MAPS.maps.length) {
      root.innerHTML = `<div class="empty-state"><h3>地图数据没有加载</h3><p>请确认 maps.js 与页面在一起，或重新下载完整发布包。</p></div>`;
      return;
    }
    const mv = ensureMapView();
    const map = WIKI_MAP_BY_ID[mv.mapId];
    const floor = map.floors.find(f => f.key === mv.floorKey) || map.floors[0];
    const floorIndex = map.floors.findIndex(f => f.key === floor.key);
    const upperFloor = floorIndex >= 0 ? map.floors[floorIndex + 1] : null;
    const lowerFloor = floorIndex > 0 ? map.floors[floorIndex - 1] : null;
    const renderKey = map.id + '|' + floor.key;
    if (!force && ui.mapRenderedKey === renderKey && root.querySelector('#map-viewport')) {
      updateMapCategoryControls(map, mv);
      renderMapOverlays();
      return;
    }
    ui.mapRenderedKey = renderKey;

    const mapOptions = EFT_MAPS.maps.map(m => `<option value="${esc(m.id)}"${m.id === map.id ? ' selected' : ''}>${esc(m.name)}</option>`).join('');
    const thumbButtons = EFT_MAPS.maps.map(m => {
      const thumb = EFT_MAPS.thumbs && EFT_MAPS.thumbs[m.id];
      return `<button type="button" class="wiki-map-thumb${m.id === map.id ? ' is-active' : ''}" data-map-pick="${esc(m.id)}" title="${esc(m.name)}：${esc(m.time)}" aria-label="${esc(m.name)}">
        ${thumb ? `<img src="${esc(thumb)}" alt="" loading="lazy">` : `<span class="wiki-map-thumb-fallback">${esc(m.name.slice(0, 1))}</span>`}
        <span>${esc(m.name)}</span>
      </button>`;
    }).join('');
    const floorTabs = map.floors.map(f => `<button type="button" class="map-floor-tab${f.key === floor.key ? ' is-active' : ''}" data-map-floor="${esc(f.key)}" role="tab" aria-selected="${f.key === floor.key}">${esc(f.name)}</button>`).join('');
    const sourceUrl = map.page || (EFT_MAPS.sourceBase + '/map/' + map.id);
    root.innerHTML = `<div class="map-page-head">
      <div class="map-page-title">
        <p class="eyebrow">WIKI INTERACTIVE MAPS</p>
        <h1>全地图</h1>
        <p class="lede">来自逃离塔科夫中文 Wiki 的底图、出生点、撤离点和任务标注。拖动平移，滚轮缩放；点击任务标记直接打开任务 Wiki，其他标记查看详情。</p>
      </div>
    </div>
    <div class="map-live-hint">${icon('camera')}<span>战局内用游戏设置的截图按键截图后，会自动识别当前地图，并显示人物位置与朝向。需要游戏截图文件名带坐标（原图不要改名）。</span></div>
    <div class="wiki-map-picker">
      <label for="map-view-select">选择地图</label>
      <select id="map-view-select">${mapOptions}</select>
      <span class="wiki-map-picker-count">${EFT_MAPS.maps.length} 张地图</span>
    </div>
    <div class="wiki-map-thumbrail" aria-label="全部地图缩略图">${thumbButtons}</div>
    <div class="map-meta-row">
      <strong>${esc(map.name)}</strong>
      ${map.time ? `<span>${esc(map.time)}</span>` : ''}
      ${map.players ? `<span>${esc(map.players)}</span>` : ''}
      <span>${map.floors.length} 层</span>
      <span>${map.markers.length} 个标注</span>
    </div>
    <div class="map-toolbar">
      <div class="map-floor-tabs" role="tablist" aria-label="楼层">${floorTabs}</div>
      <div class="map-toolbar-actions">
        <button type="button" class="icon-btn map-zoom-btn" data-map-zoom="out" title="缩小" aria-label="缩小">−</button>
        <span class="map-zoom-label" data-map-zoom-label>100%</span>
        <button type="button" class="icon-btn map-zoom-btn" data-map-zoom="in" title="放大" aria-label="放大">＋</button>
        <button type="button" class="ghost-btn map-fit-btn" data-map-fit title="重新适配窗口大小">复位</button>
      </div>
    </div>
    <div class="map-tools-shell" id="map-tools-shell">
    <div class="map-filter-row" id="map-filter-row">
      <input id="map-search-input" type="search" placeholder="搜索标注：任务、撤离点、钥匙…" value="${esc(mv.query)}" autocomplete="off" spellcheck="false" aria-label="搜索地图标注">
      <details class="map-category-filter" id="map-category-filter">
        <summary class="map-category-filter-toggle" aria-label="按标注类型筛选">
          <span id="map-category-summary">标注类型</span><span class="map-category-chevron">${icon('chevron')}</span>
        </summary>
        <div class="map-category-menu" id="map-category-menu" role="group" aria-label="标注类型">${mapCategoryMenuHtml(map, mv)}</div>
      </details>
    </div>
    <div class="map-current-task-note" id="map-current-task-note" hidden><span id="map-current-task-note-text"></span><button type="button" class="map-current-task-clear" data-map-current-tasks-off>关闭筛选</button></div>
    <div class="map-label-panel" id="map-label-panel">
      <div class="map-label-panel-head">
        <button type="button" class="map-label-panel-toggle" data-map-label-list-toggle aria-expanded="${ui.mapLabelListOpen ? 'true' : 'false'}" aria-controls="map-label-list">
          ${icon('list')}<span>选择要显示的标签</span><span class="map-label-summary" id="map-label-summary"></span><span class="map-label-chevron">${icon(ui.mapLabelListOpen ? 'chevron' : 'chevronRight')}</span>
        </button>
        <label class="map-label-check"><input type="checkbox" id="map-labels-toggle"><span>全选当前筛选</span></label>
      </div>
      <div id="map-label-list" class="map-label-list" ${ui.mapLabelListOpen ? '' : 'hidden'}></div>
    </div>
    </div>
    <aside id="raid-task-sidebar" class="raid-task-sidebar" hidden></aside>
    <div class="map-viewport" id="map-viewport" aria-label="${esc(map.name)}互动地图">
    <div class="map-stage" id="map-stage" style="width:${floor.w}px;height:${floor.h}px">
      <div id="map-floor-img" class="map-floor-img" role="img" aria-label="${esc(map.name)} ${esc(floor.name)} 地图"></div>
        <svg id="map-areas" class="map-areas" viewBox="0 0 ${floor.w} ${floor.h}" preserveAspectRatio="none" aria-hidden="true"></svg>
        <div id="map-markers" class="map-markers"></div>
      </div>
      <div class="map-loading" id="map-loading">地图加载中…</div>
      <div class="map-viewport-hint">拖动平移 · 滚轮缩放</div>
      <div class="raid-floor-switch" aria-label="切换地图楼层">
        <button type="button" class="raid-floor-btn" data-raid-floor-step="1" aria-label="${upperFloor ? '切换到上一层：' + esc(upperFloor.name) : '已经是最高层'}" title="${upperFloor ? '上一层：' + esc(upperFloor.name) : '已经是最高层'}" ${upperFloor ? '' : 'disabled'}>${icon('arrowUp')}</button>
        <span class="raid-floor-label" data-raid-floor-label aria-live="polite">${esc(floor.name)}</span>
        <button type="button" class="raid-floor-btn" data-raid-floor-step="-1" aria-label="${lowerFloor ? '切换到下一层：' + esc(lowerFloor.name) : '已经是最底层'}" title="${lowerFloor ? '下一层：' + esc(lowerFloor.name) : '已经是最底层'}" ${lowerFloor ? '' : 'disabled'}>${icon('arrowDown')}</button>
      </div>
      <div class="raid-map-actions" aria-label="定位模式地图操作">
        <button type="button" data-map-zoom="in" title="放大地图" aria-label="放大地图">＋</button>
        <button type="button" data-map-zoom="out" title="缩小地图" aria-label="缩小地图">−</button>
        <button type="button" data-map-locate-self title="回到我的位置" aria-label="回到我的位置">${icon('target')}</button>
      </div>
    </div>
    <div class="map-view-foot">
      <span id="map-marker-count" class="map-marker-count"></span>
      <a class="map-wiki-link" href="${esc(sourceUrl)}" target="_blank" rel="noopener noreferrer">Wiki 原页 ${icon('external')}</a>
    </div>
    <div id="map-player-status" class="map-player-status" hidden></div>
    <div id="map-marker-detail" class="map-marker-detail"></div>
    <details class="map-desc-box"><summary>${icon('map')}地图简介</summary><p>${esc(map.desc || 'Wiki 暂无地图简介。')}</p></details>
    <div class="map-source-note">${icon('info')}<span>底图、图标与标注来自 <a href="${esc(EFT_MAPS.sourceIndex || 'https://www.eftarkov.com/map')}" target="_blank" rel="noopener noreferrer">${esc(EFT_MAPS.sourceName || '逃离塔科夫中文Wiki')}</a>（抓取日期：${esc(EFT_MAPS.generatedAt || '未记录')}）。游戏更新后请以 Wiki 原页为准。</span></div>`;

    const activeThumb = root.querySelector('.wiki-map-thumb.is-active');
    const thumbRail = root.querySelector('.wiki-map-thumbrail');
    if (activeThumb && thumbRail) thumbRail.scrollLeft = Math.max(0, activeThumb.offsetLeft - 24);
    renderMapOverlays();
    requestAnimationFrame(() => { if (ui.mapRenderedKey === renderKey) fitMapToViewport(); });
    hydrateMapFloorImage(map, floor);
  }
  function renderMapOverlays(keepLabelList) {
    const mv = ensureMapView();
    const map = WIKI_MAP_BY_ID[mv.mapId];
    if (!map) return;
    const viewMarkers = mapViewMarkers(map, mv);
    const floor = viewMarkers.floor;
    const floorMarkers = viewMarkers.floorMarkers;
    const markers = viewMarkers.markers;
    if (mv.selectedId && !markers.some(m => m.id === mv.selectedId)) mv.selectedId = null;
    const selected = mv.selectedId ? markers.find(m => m.id === mv.selectedId) : null;
    const areas = markers.filter(m => Array.isArray(m.pts) && m.pts.length >= 3);
    const areasEl = $('#map-areas');
    if (areasEl) {
      areasEl.innerHTML = areas.map(m => {
        const color = mapColor(m.col);
        const pts = m.pts.map(p => `${p[0]},${p[1]}`).join(' ');
        return `<polygon points="${pts}" data-map-marker="${esc(m.id)}" fill="${esc(color)}" stroke="${esc(color)}" style="fill-opacity:.15;stroke-opacity:.82" />`;
      }).join('');
    }
    const markersEl = $('#map-markers');
    if (markersEl) {
      const playerHtml = playerFixOnCurrentView(mv) ? mapPlayerMarkerHtml(ui.playerFix) : '';
      const floorHints = mapFloorHints(map, floor.key);
      markersEl.innerHTML = markers.map(m => mapMarkerHtml(m, m.id === mv.selectedId, mv, floorHints, floor.key)).join('') + playerHtml;
    }
    const countEl = $('#map-marker-count');
    if (countEl) countEl.textContent = `${markers.length} / ${floorMarkers.length} 个标注`;
    renderMapPlayerStatus(map, floor);
    const detail = $('#map-marker-detail');
    if (detail) detail.innerHTML = mapMarkerDetailHtml(map, floor, selected);
    applyMapTransform();
    updateMapCategoryControls(map, mv);
    if (keepLabelList) updateMapLabelPanelState(map, mv);
    else renderMapLabelList();
    updateMapCurrentTaskFilterNote(map, markers);
  }
  function applyMapTransform() {
    const mv = ui.mapView;
    const stage = $('#map-stage');
    if (!mv || !stage) return;
    const vp = $('#map-viewport');
    mv.circleSize = ui.raidFocus && ui.raidMapOnly && vp ? [vp.clientWidth,vp.clientHeight] : null;
    stage.style.transform = `translate(${mv.panX}px, ${mv.panY}px) scale(${mv.scale})`;
    stage.style.setProperty('--map-inv', String(1 / (mv.scale || 1)));
    const label = $('[data-map-zoom-label]');
    if (label) label.textContent = (mv.fitScale ? Math.round(mv.scale / mv.fitScale * 100) : 100) + '%';
  }
  function fitMapToViewport() {
    const mv = ensureMapView();
    const map = WIKI_MAP_BY_ID[mv.mapId];
    const vp = $('#map-viewport');
    if (!map || !vp) return;
    const floor = map.floors.find(f => f.key === mv.floorKey) || map.floors[0];
    const vw = vp.clientWidth, vh = vp.clientHeight;
    if (!vw || !vh) return;
    // In focus mode fill the circle rather than letterboxing a wide floor.
    const circle = ui.raidFocus && ui.raidMapOnly;
    mv.fitScale = circle ? Math.min(vw, vh) / Math.min(floor.w, floor.h)
      : Math.min(vw / floor.w, vh / floor.h) * 0.97;
    // Floor images include transparent margins around the playable area.
    const scale = mv.fitScale * (circle ? 1.85 : 1);
    mv.scale = scale;
    mv.panX = (vw - floor.w * scale) / 2; mv.panY = (vh - floor.h * scale) / 2;
    mv.autoFit = true;
    applyMapTransform();
  }
  function zoomMapAt(clientX, clientY, factor) {
    const mv = ui.mapView, vp = $('#map-viewport');
    if (!mv || !vp || !mv.fitScale) return;
    const next = clamp(mv.scale * factor, mv.fitScale * 0.6, mv.fitScale * 12);
    if (Math.abs(next - mv.scale) < 0.0001) return;
    const rect = vp.getBoundingClientRect();
    const px = (clientX - rect.left)/circleScale(), py = clientY - rect.top;
    mv.panX = px - (px - mv.panX) * (next / mv.scale);
    mv.panY = py - (py - mv.panY) * (next / mv.scale);
    mv.scale = next; mv.autoFit = false;
    applyMapTransform();
  }
  function zoomMapByButton(direction) {
    const vp = $('#map-viewport'); if (!vp) return;
    const rect = vp.getBoundingClientRect();
    zoomMapAt(rect.left + rect.width / 2, rect.top + rect.height / 2, direction === 'in' ? 1.25 : 0.8);
  }
  async function hydrateMapFloorImage(map, floor) {
    const seq = ++ui.mapImageSeq;
    const key = map.id + '/' + floor.key;
    try {
      let svgText = mapSvgTextCache.get(key);
      if (!svgText) {
        const b64 = EFT_MAPS.assets && EFT_MAPS.assets[key];
        if (!b64) throw new Error('缺少地图底图');
        if (typeof DecompressionStream === 'undefined') throw new Error('当前 Edge 版本不支持地图解压');
        const bytes = Uint8Array.from(atob(b64), c => c.charCodeAt(0));
        svgText = await new Response(new Blob([bytes]).stream().pipeThrough(new DecompressionStream('gzip'))).text();
        mapSvgTextCache.set(key, svgText);
      }
      if (seq !== ui.mapImageSeq || !ui.mapView || ui.mapView.mapId !== map.id || ui.mapView.floorKey !== floor.key) return;
      const holder = $('#map-floor-img'); if (!holder) return;
      const parsed = new DOMParser().parseFromString(svgText, 'image/svg+xml');
      if (parsed.getElementsByTagName('parsererror').length) throw new Error('地图 SVG 解析失败');
      const sourceSvg = parsed.documentElement;
      if (!sourceSvg || sourceSvg.localName !== 'svg') throw new Error('地图底图不是有效的 SVG');
      // These are trusted offline map assets; strip active content defensively
      // before bringing the vector DOM into the page.
      Array.from(parsed.querySelectorAll('script, foreignObject')).forEach(node => node.remove());
      // The source SVGs use generic ids like "main", "wrapper" and "border".
      // Prefix every id and its url(#...) reference before inlining so they
      // cannot collide with the page or with another inline map asset.
      const idPrefix = 'tqo-map-' + map.id + '-' + String(floor.key).replace(/[^a-zA-Z0-9_-]/g, '_') + '-';
      const svgIds = new Set();
      Array.from(parsed.querySelectorAll('[id]')).forEach(node => {
        const oldId = node.getAttribute('id');
        if (!oldId) return;
        svgIds.add(oldId);
        node.setAttribute('id', idPrefix + oldId);
      });
      if (svgIds.size) {
        [sourceSvg, ...Array.from(parsed.querySelectorAll('*'))].forEach(node => {
          Array.from(node.attributes).forEach(attr => {
            let value = attr.value.replace(/url\(#([^)]+)\)/g, (whole, id) => svgIds.has(id) ? 'url(#' + idPrefix + id + ')' : whole);
            if ((attr.localName === 'href' || attr.name === 'xlink:href') && value.charAt(0) === '#' && svgIds.has(value.slice(1))) value = '#' + idPrefix + value.slice(1);
            if (value !== attr.value) node.setAttribute(attr.name, value);
          });
        });
      }
      holder.replaceChildren(document.importNode(sourceSvg, true));
      if (seq !== ui.mapImageSeq) return;
      const vp = $('#map-viewport'); if (vp) vp.classList.add('is-ready');
    } catch (err) {
      if (seq !== ui.mapImageSeq) return;
      const vp = $('#map-viewport'); if (vp) vp.classList.add('is-error');
      const loading = $('#map-loading'); if (loading) loading.textContent = '地图底图加载失败。请打开 Wiki 原页查看。';
    }
  }
  function switchWikiMap(mapId) {
    if (!WIKI_MAP_BY_ID[mapId]) return;
    ui.mapView = { mapId: mapId, floorKey: '', query: '', selectedId: null, scale: 1, panX: 0, panY: 0, autoFit: true, fitScale: 1 };
    ensureMapView();
    renderMapView(true);
  }
  function switchWikiMapFloor(floorKey) {
    const mv = ensureMapView();
    const map = WIKI_MAP_BY_ID[mv.mapId];
    if (!map || !map.floors.some(f => f.key === floorKey)) return false;
    mv.floorKey = floorKey; mv.selectedId = null; mv.autoFit = true;
    renderMapView(true);
    return true;
  }
  function selectWikiMapMarker(id) {
    const mv = ensureMapView();
    mv.selectedId = mv.selectedId === id ? null : id;
    renderMapOverlays();
  }
  function findWikiMapMarker(id) {
    const mv = ensureMapView();
    const map = WIKI_MAP_BY_ID[mv.mapId];
    if (!map) return null;
    return map.markers.find(m => String(m.id) === String(id)) || null;
  }
  function openWikiMapMarkerTask(marker) {
    if (!marker || !marker.tid) return false;
    if (!ui.raidFocus) {
      ensureMapView().selectedId = marker.id;
      renderMapOverlays();
    }
    openWikiInBrowser('https://www.eftarkov.com/task/' + encodeURIComponent(marker.tid));
    return true;
  }
  function clearPlayerFix() {
    if (!ui.playerFix) return;
    ui.playerFix = null;
    if (state.tab === 'maps') renderMapOverlays();
  }
  function setRaidFocusForMap(mapKey, resetSnapshot = false) {
    if (resetSnapshot || !ui.raidFocus || ui.raidFocusMapKey !== mapKey || !Array.isArray(ui.raidFocusTaskIds)) {
      if (resetSnapshot) ui.raidMapOnly = false;
      ui.raidFocus = true;
      if (resetSnapshot) syncPureMapWindow();
      ui.raidFocusMapKey = mapKey;
      ui.raidFocusTaskIds = getFocusTasks(mapKey).map(t => t.id);
      ui.raidExpandedTaskIds = [];
      // Entering / resuming positioning mode starts with the task list folded
      // into its left-edge tab. Click the tab to open it.
      ui.priorityOnly = false;
      ui.raidSidebarCollapsed = true;
      clearFocusListCollapseTimers();
      setBgOpacityDockOpen(false);
    }
  }
  function enterRaidFocusFromStart(live) {
    const map = WIKI_MAP_BY_ID[live.mapId];
    if (!map) return false;
    const mapKey = map.k && MAP_BY_KEY[map.k] ? map.k : currentMap();
    if (MAP_BY_KEY[mapKey]) state.maps[state.mode] = mapKey;
    recompute();
    ui.playerFix = null;
    setRaidFocusForMap(mapKey, true);
    state.tab = 'maps'; saveState();
    const keepFloor = !!(ui.mapView && ui.mapView.mapId === map.id && map.floors.some(f => f.key === ui.mapView.floorKey));
    const floorKey = keepFloor ? ui.mapView.floorKey : ((map.floors.find(f => f.key === '1') || map.floors[0] || {}).key || '');
    resetMapViewForLiveLocation(map.id, floorKey);
    ui.mapRenderedKey = '';
    renderAll();
    window.scrollTo(0, 0);
    const targetMapId = map.id;
    requestAnimationFrame(() => {
      if (state.tab === 'maps' && ui.mapView && ui.mapView.mapId === targetMapId && !ui.playerFix) fitMapToViewport();
    });
    showToast('已进入战局 · ' + map.name + '；用游戏设置的截图按键截图显示人物位置', { type: 'success', icon: 'map', duration: 3800 });
    return true;
  }
  function suppressRaidAutoFocusForCurrentRaid() {
    const raidId = ui.liveRaidId || '';
    if (!raidId) return;
    ui.autoFocusSuppressedRaidId = raidId;
    try { localStorage.setItem(RAID_AUTO_FOCUS_STORAGE_KEY, raidId); } catch (err) {}
  }
  function clearRaidAutoFocusSuppression() {
    if (!ui.autoFocusSuppressedRaidId) return;
    ui.autoFocusSuppressedRaidId = '';
    try { localStorage.removeItem(RAID_AUTO_FOCUS_STORAGE_KEY); } catch (err) {}
  }
  function handleLiveMapStatus(live) {
    if (!live) return;
    const session = String(live.session || '');
    const sessionChanged = !!session && session !== ui.liveMapSession;
    if (sessionChanged) {
      ui.liveMapSession = session;
      ui.liveMapHandledSeq = 0;
      ui.autoFocusedRaidId = '';
    }
    const seq = Number(live.sequence) || 0;
    if (seq <= ui.liveMapHandledSeq) {
      // The helper restarts with an empty snapshot (sequence 0). Do not leave
      // the page stuck in positioning mode with a dead link state.
      if (sessionChanged && ui.raidFocus && !live.hasFix && live.reason !== 'raid-started') exitRaidFocus();
      return;
    }
    ui.liveMapHandledSeq = seq;
    const statusRaidId = live.activeRaid || live.raidId || '';
    if (statusRaidId) ui.liveRaidId = statusRaidId;
    const raidId = statusRaidId || ui.liveRaidId || '';
    const raidFocusSuppressed = !!raidId && ui.autoFocusSuppressedRaidId === raidId;
    // A screenshot may arrive before the first poll. Consume the entry only once.
    if (live.autoFocus && raidId && !raidFocusSuppressed && ui.autoFocusedRaidId !== raidId) {
      const entry = {mapId:live.activeMap || live.mapId};
      if (enterRaidFocusFromStart(entry)) {
        ui.autoFocusedRaidId = raidId;
        toggleRaidMapOnly(true);
        if (!ui.helper.hotkeyOk) showToast('解锁快捷键不可用，本局未自动锁定。',{type:'danger'});
        if (!live.hasFix) return;
      }
    }
    if (!live.hasFix) {
      if (live.reason === 'raid-started' && live.mapId) {
        // Auto-focus once per raid entry. A manual mode choice for this raid
        // survives repeated raid-started/screenshot updates and page reloads.
        if (raidFocusSuppressed || (raidId && ui.autoFocusedRaidId === raidId)) return;
        if (enterRaidFocusFromStart(live)) {
          if (raidId) ui.autoFocusedRaidId = raidId;
          return;
        }
      }
      const wasFocus = ui.raidFocus;
      clearPlayerFix();
      if (live.reason === 'raid-ended') {
        ui.liveRaidId = '';
        ui.autoFocusedRaidId = '';
        clearRaidAutoFocusSuppression();
        if (ui.raidFocus) exitRaidFocus();
        if (wasFocus) showToast('战局已结束，已恢复完整界面', { type: 'success', duration: 3600 });
      } else if (live.reason === 'no-coordinates' && !live.activeRaid) {
        if (ui.raidFocus) exitRaidFocus();
      } else if (live.reason === 'no-map') {
        showToast(live.error || '已读取截图坐标，但没能识别当前地图。', { type: 'danger', duration: 7200 });
      }
      return;
    }
    if (raidFocusSuppressed && !ui.raidFocus) return;
    const located = locateLiveMapFix(live);
    if (located.error) {
      clearPlayerFix();
      if (located.map) {
        const errMapKey = located.map.k && MAP_BY_KEY[located.map.k] ? located.map.k : currentMap();
        if (MAP_BY_KEY[errMapKey]) state.maps[state.mode] = errMapKey;
        recompute();
        if (ui.raidFocus) setRaidFocusForMap(errMapKey);
        state.tab = 'maps'; saveState();
        resetMapViewForLiveLocation(located.map.id, located.floorKey || '');
        ensureMapView();
        ui.mapRenderedKey = '';
        renderAll();
        window.scrollTo(0, 0);
        requestAnimationFrame(() => { if (state.tab === 'maps') fitMapToViewport(); });
      }
      showToast(located.error, { type: 'danger', duration: 7200 });
      return;
    }
    const mapKey = located.map.k && MAP_BY_KEY[located.map.k] ? located.map.k : currentMap();
    if (MAP_BY_KEY[mapKey]) state.maps[state.mode] = mapKey;
    recompute();
    if (!raidFocusSuppressed) {
      if (raidId) ui.autoFocusedRaidId = raidId;
      setRaidFocusForMap(mapKey);
    }
    ui.playerFix = {
      mapId: located.map.id, floorKey: located.floorKey, x: located.x, y: located.y, heading: located.heading,
      file: live.file || '', capturedAt: live.capturedAt || '', receivedAt: Date.now()
    };
    if (!raidFocusSuppressed) state.tab = 'maps';
    saveState();
    resetMapViewForLiveLocation(located.map.id, located.floorKey);
    ui.mapRenderedKey = '';
    renderAll();
    if (!raidFocusSuppressed) window.scrollTo(0, 0);
    const targetMapId = located.map.id;
    requestAnimationFrame(() => {
      if (state.tab !== 'maps' || !ui.mapView || ui.mapView.mapId !== targetMapId) return;
      fitMapToViewport();
      focusMapOnPlayer();
    });
    showToast('已按截图定位 · ' + located.map.name + ' · ' + located.floor.name + (raidFocusSuppressed ? '（保持常规模式）' : ''), { type: 'success', icon: 'target', duration: 4200 });
  }

  function raidTaskObjectiveText(t, mapKey) {
    const out = [];
    if (t.fobj || !t.obj || !t.obj.length) {
      (t.wobj || []).forEach(line => { if (line) out.push(String(line)); });
    } else {
      applicableObjectives(t, mapKey).forEach(o => { if (o.t) out.push(o.t + (o.n ? ' ×' + o.n : '')); });
    }
    return out.filter(Boolean).join('；') || '当前地图没有可直接推进的目标说明';
  }
  function raidTaskHTML(t, mapKey) {
    const done = isDone(t.id);
    const expanded = Array.isArray(ui.raidExpandedTaskIds) && ui.raidExpandedTaskIds.includes(t.id);
    const objText = raidTaskObjectiveText(t, mapKey);
    const chips = prepChipsForTask(t, mapKey);
    const chipHtml = chips.length ? `<div class="raid-task-items">${chips.map(ch => `<span class="raid-task-item" title="${esc(ch.text)}">${icon(ch.kind === 'key' ? 'key' : ch.kind === 'bring' ? 'backpack' : ch.kind === 'use' ? 'list' : 'box')}${esc(ch.text)}</span>`).join('')}</div>` : '';
    const wikiUrl = t.wiki || ('https://www.eftarkov.com/task/' + t.id);
    const detailId = 'raid-task-detail-' + esc(t.id);
    return `<article class="raid-task ${done ? 'is-done' : ''} ${expanded ? 'is-expanded' : ''}" data-raid-task="${esc(t.id)}">
      <label class="raid-task-check" title="${done ? '取消完成标记' : '完成后勾选，写入任务状态'}">
        <input type="checkbox" data-done-toggle="${esc(t.id)}" ${done ? 'checked' : ''} aria-label="标记 ${esc(t.name)} 为已完成">
        <span class="raid-task-box" aria-hidden="true">${icon('check')}</span>
      </label>
      <div class="raid-task-main">
        <div class="raid-task-titleline">
          <a class="raid-task-name" href="${esc(wikiUrl)}" target="_blank" rel="noopener noreferrer" title="在默认浏览器打开 Wiki：${esc(t.name)}">${esc(t.name)}</a>
          <button type="button" class="raid-task-detail-toggle" data-raid-task-toggle="${esc(t.id)}" aria-expanded="${expanded}" aria-controls="${detailId}" aria-label="${expanded ? '收起' : '展开'} ${esc(t.name)} 的描述与需求" title="${expanded ? '收起任务详情' : '展开任务描述与需求'}">${icon(expanded ? 'chevron' : 'chevronRight')}</button>
        </div>
        <div class="raid-task-trader">${traderAvatar(t.tr, 'avatar-sm')}<span class="raid-task-trader-name">${esc(traderName(t.tr))}</span></div>
        <div class="raid-task-detail" id="${detailId}" ${expanded ? '' : 'hidden'}>
          <div class="raid-task-obj" title="${esc(objText)}">${esc(objText)}</div>
          ${chipHtml}
        </div>
        ${priorityButton(t)}
        <label class="raid-task-defer" title="暂不想做：移到侧栏下方“暂不想做”列表，并从地图隐藏该任务的标记">
          <input type="checkbox" data-defer-toggle="${esc(t.id)}" aria-label="暂不想做：${esc(t.name)}">
          <span>暂不想做</span>
        </label>
      </div>
    </article>`;
  }
  function raidDeferredRowHTML(t) {
    return `<label class="raid-deferred-item" title="取消勾选，移回任务列表并恢复地图标记">
      <input type="checkbox" data-defer-toggle="${esc(t.id)}" checked aria-label="取消暂不想做：${esc(t.name)}">
      <span class="raid-deferred-name">${esc(t.name)}</span>
    </label>`;
  }
  function renderRaidFocusSidebar() {
    const host = $('#raid-task-sidebar');
    if (!host) return;
    host.onpointerleave = function () {
      if (!ui.raidFocus || ui.raidSidebarCollapsed) return;
      // Leaving the whole “任务列表” sidebar starts a short grace period. If the
      // pointer comes back within it the timer is cancelled; otherwise the
      // whole list folds into its narrow left-edge tab.
      scheduleFocusListCollapse('raidSidebar', function () {
        if (!ui.raidFocus || ui.raidSidebarCollapsed) return;
        ui.raidExpandedTaskIds = [];
        toggleRaidSidebar();
      });
    };
    if (!ui.raidFocus) { host.hidden = true; host.innerHTML = ''; return; }
    host.hidden = false;
    const deferredCount = deferredTaskList().length;
    const activeTaskCount = (Array.isArray(ui.raidFocusTaskIds) ? ui.raidFocusTaskIds : []).filter(id => !isDeferred(id)).length;
    if (ui.raidSidebarCollapsed) {
      host.innerHTML = `<div class="raid-task-collapsed-drag" data-window-drag title="按住拖动窗口" aria-label="按住拖动窗口">${icon('grip')}<span>拖动</span></div>
        <button type="button" class="raid-task-collapsed-exit" data-exit-raid-focus title="切换到常规模式，显示完整界面" aria-label="切换到常规模式">${icon('x')}<span>常规</span></button>
        <button type="button" class="raid-task-expand" data-toggle-raid-sidebar title="展开任务列表" aria-label="展开任务列表" aria-expanded="false">${icon('chevronRight')}<span>任务列表${countLabel(activeTaskCount)}</span></button>
        <button type="button" class="raid-task-expand priority-expand" data-open-priority aria-label="展开专注列表">${icon('target')}<span>专注列表 ${(ui.raidFocusTaskIds || []).filter(isPriority).length}</span></button>
        <button type="button" class="raid-task-expand raid-deferred-expand" data-open-raid-deferred title="展开暂不想做列表" aria-label="展开暂不想做列表">${icon('list')}<span>暂不想做${deferredCount ? ' ' + deferredCount : ''}</span></button>`;
      return;
    }
    const mapKey = ui.raidFocusMapKey || currentMap();
    const ids = Array.isArray(ui.raidFocusTaskIds) ? ui.raidFocusTaskIds : [];
    const tasks = ids.map(id => currentTasks()[id]).filter(t => t && !isDeferred(t.id));
    const deferredTasks = deferredTaskList();
    const doneCount = tasks.filter(t => isDone(t.id)).length;
    const map = ui.mapView ? WIKI_MAP_BY_ID[ui.mapView.mapId] : null;
    const floor = map && ui.mapView ? map.floors.find(f => f.key === ui.mapView.floorKey) : null;
    const listHtml = tasks.length
      ? tasks.map(t => raidTaskHTML(t, mapKey)).join('')
      : `<div class="raid-task-empty">${icon('pin')}<span>本图暂无已接取任务。可在任务搜索里查看详情或手动补录。</span></div>`;
    host.innerHTML = `<div class="raid-task-head">
        <div class="raid-task-head-copy" data-window-drag title="按住拖动窗口">
          <strong>${ui.priorityOnly ? '专注列表' : '任务列表'}</strong>
          <span class="raid-task-map">${esc(map ? map.name : mapName(mapKey))}${floor ? ' · ' + esc(floor.name) : ''} · 完成 ${doneCount}/${tasks.length}</span>
        </div>
        <button type="button" class="raid-task-collapse" data-toggle-raid-sidebar title="收起任务列表" aria-label="收起任务列表" aria-expanded="true">${icon('arrowLeft')}</button>
        <button type="button" class="raid-task-exit is-labeled" data-exit-raid-focus title="切换到常规模式，显示完整界面" aria-label="切换到常规模式">${icon('x')}<span>常规</span></button>
      </div>
      <button class="priority-switch" type="button" data-priority-switch>${ui.priorityOnly ? '返回任务列表' : '专注列表 · ' + tasks.filter(t => isPriority(t.id)).length}</button>
      <div class="raid-task-list">${ui.priorityOnly ? priorityList(tasks) : listHtml}</div>
      <div class="raid-deferred-block" ${ui.priorityOnly ? 'hidden' : ''}>
        <div class="raid-deferred-head">${icon('list')}<span>暂不想做</span><span class="raid-deferred-count">${deferredTasks.length}</span></div>
        <div class="raid-deferred-list">${deferredTasks.length ? deferredTasks.map(raidDeferredRowHTML).join('') : '<div class="raid-deferred-empty">暂无暂不想做任务</div>'}</div>
      </div>
      <div class="raid-task-foot">${ui.priorityOnly ? '仅显示本图专注任务' : '点击任务框展开 · 勾选即保存'}</div>`;
  }
  function toggleRaidSidebar() {
    if (!ui.raidFocus) return;
    cancelFocusListCollapse('raidSidebar');
    ui.raidSidebarCollapsed = !ui.raidSidebarCollapsed;
    if (ui.raidSidebarCollapsed) ui.raidExpandedTaskIds = [];
    renderAll();
    requestAnimationFrame(() => {
      if (state.tab === 'maps' && ui.mapView) {
        fitMapToViewport();
        if (playerFixOnCurrentView(ui.mapView)) focusMapOnPlayer();
      }
    });
  }
  function toggleRaidTaskDetail(id) {
    if (!ui.raidFocus || !id) return;
    const list = $('.raid-task-list');
    const scrollTop = list ? list.scrollTop : 0;
    const wasExpanded = Array.isArray(ui.raidExpandedTaskIds) && ui.raidExpandedTaskIds.includes(id);
    // Accordion: expanding a task closes any other expanded task in this raid sidebar.
    ui.raidExpandedTaskIds = wasExpanded ? [] : [id];
    renderRaidFocusSidebar();
    const nextList = $('.raid-task-list');
    if (nextList) nextList.scrollTop = scrollTop;
  }
  function exitRaidFocus() {
    if (!ui.raidFocus) return;
    ui.raidFocus = false;
    ui.raidMapOnly = false;
    syncPureMapWindow();
    ui.raidFocusMapKey = '';
    ui.raidFocusTaskIds = [];
    ui.raidExpandedTaskIds = [];
    clearFocusListCollapseTimers();
    setBgOpacityDockOpen(false);
    renderAll();
    requestAnimationFrame(() => {
      if (state.tab === 'maps' && ui.mapView) {
        fitMapToViewport();
        if (playerFixOnCurrentView(ui.mapView)) focusMapOnPlayer();
      }
    });
  }
  const circleStorageKey = 'tarkov.focus.diameter';
  function setCircleDiameter(px) {
    document.documentElement.style.setProperty('--focus-diameter', Math.round(px) + 'px');
  }
  function toggleRaidMapOnly(force) {
    if (!ui.raidFocus) return false;
    const next = typeof force === 'boolean' ? force : !ui.raidMapOnly;
    if (next === ui.raidMapOnly) return true;
    const vp = $('#map-viewport'), mv = ui.mapView;
    const center = vp && mv && mv.scale && !mv.autoFit ? {
      x: (vp.clientWidth / 2 - mv.panX) / mv.scale,
      y: (vp.clientHeight / 2 - mv.panY) / mv.scale,
      scale: mv.scale
    } : null;
    if (next) {
      let saved;
      try { saved = Number(localStorage.getItem(circleStorageKey)); } catch {}
      saved=Number(ui.helper?.circleDiameter)||saved;
      setCircleDiameter(saved >= 160 && saved <= 16384 ? saved : Math.min(innerWidth,innerHeight) - 12);
    }
    ui.raidMapOnly = next;
    syncPureMapWindow();
    if (next) {
      ui.drawerId = null; ui.drawerStack = []; ui.drawerScroll = 0;
      ui.modal = null;
      ui.mapLabelListOpen = false;
      ui.raidExpandedTaskIds = [];
      setBgOpacityDockOpen(false);
      const category = $('#map-category-filter'); if (category) category.open = false;
    }
    renderAll();
    requestAnimationFrame(() => {
      if (ui.raidFocus && state.tab === 'maps' && ui.mapView) {
        fitMapToViewport();
        if (ui.playerFix && playerFixOnCurrentView(ui.mapView)) focusMapOnPlayer();
        else if (center && mv === ui.mapView && vp && vp.isConnected) {
          mv.scale = center.scale;
          mv.panX = vp.clientWidth / 2 - center.x * mv.scale;
          mv.panY = vp.clientHeight / 2 - center.y * mv.scale;
          mv.autoFit = false;
          applyMapTransform();
        }
      }
    });
    return true;
  }
  function consumeHelperMapOnlyHotkey(sequence) {
    const seq = Number(sequence) || 0;
    if (ui.helperMapOnlySeq === null) { ui.helperMapOnlySeq = seq; return; }
    if (seq <= ui.helperMapOnlySeq) return;
    const presses = seq - ui.helperMapOnlySeq;
    ui.helperMapOnlySeq = seq;
    if (presses % 2 === 1) toggleRaidMapOnly();
  }

  function enterRaidFocusManually() {
    suppressRaidAutoFocusForCurrentRaid();
    let mapKey = currentMap();
    if (state.tab === 'maps') {
      const shown = WIKI_MAP_BY_ID[ensureMapView().mapId];
      if (shown && shown.k && MAP_BY_KEY[shown.k]) mapKey = shown.k;
    }
    if (!MAP_BY_KEY[mapKey]) {
      showToast('请先在地图条或全地图页面选择一张具体地图，再进入定位模式。', { type: 'danger', duration: 5200 });
      return false;
    }
    const wikiMap = EFT_MAPS.maps.find(m => m.k === mapKey);
    if (!wikiMap) {
      showToast('当前地图资料尚未加载，无法进入定位模式。', { type: 'danger', duration: 5200 });
      return false;
    }
    if (state.maps[state.mode] !== mapKey) {
      state.maps[state.mode] = mapKey;
      recompute();
    }
    const fixMapKey = ui.playerFix && WIKI_MAP_BY_ID[ui.playerFix.mapId]
      ? WIKI_MAP_BY_ID[ui.playerFix.mapId].k : '';
    if (fixMapKey !== mapKey) clearPlayerFix();
    setRaidFocusForMap(mapKey, true);
    state.tab = 'maps';
    saveState();
    if (!ui.mapView || ui.mapView.mapId !== wikiMap.id) {
      const firstFloor = wikiMap.floors.find(f => f.key === '1') || wikiMap.floors[0] || {};
      resetMapViewForLiveLocation(wikiMap.id, firstFloor.key || '');
      ui.mapRenderedKey = '';
    }
    renderAll();
    window.scrollTo(0, 0);
    requestAnimationFrame(() => {
      if (state.tab !== 'maps' || !ui.mapView || ui.mapView.mapId !== wikiMap.id) return;
      fitMapToViewport();
      if (playerFixOnCurrentView(ui.mapView)) focusMapOnPlayer();
    });
    showToast('已进入定位模式 · ' + wikiMap.name + '；可点“常规”返回完整界面', { type: 'success', icon: 'map', duration: 3800 });
    return true;
  }
  function toggleRaidFocusManually() {
    suppressRaidAutoFocusForCurrentRaid();
    if (ui.raidFocus) {
      exitRaidFocus();
      showToast('已切换到常规模式', { type: 'success', duration: 3000 });
      return;
    }
    enterRaidFocusManually();
  }

  function renderAll() {
    document.documentElement.style.setProperty('--priority', state.priorityColor);
    renderTop();
    renderMapRail();
    renderQuestView();
    renderDeferredView();
    renderPrepView();
    renderMapView();
    renderRaidFocusSidebar();
    renderDrawer();
    syncBackgroundOpacityControls();
    syncFocusWindowOpacity();
  }

  /* ------------------------------------------------------------------------
     Event handling
     ------------------------------------------------------------------------ */
  function bindStaticEvents() {
    // header / tabs / map
    document.addEventListener('click', e => {
      if (e.target.closest && e.target.closest('[data-update-check]')) { checkForUpdates(true); return; }
      if (e.target.closest && e.target.closest('[data-update-dismiss]')) { dismissUpdateNotice(); return; }
      const installChoice = e.target.closest && e.target.closest('[data-update-install]');
      if (installChoice) { startUpdateInstall(installChoice.dataset.updateInstall); return; }
    });
    document.addEventListener('click', e => {
      if (e.target.closest && e.target.closest('#bg-opacity-arrow')) {
        setBgOpacityDockOpen(!ui.bgOpacityDockOpen);
        return;
      }
      if (e.target.closest && e.target.closest('[data-bg-opacity-close]')) {
        setBgOpacityDockOpen(false);
        return;
      }
    });
    const bgOpacityDock = $('#bg-opacity-dock');
    if (bgOpacityDock) {
      bgOpacityDock.addEventListener('pointerenter', cancelBgOpacityDockClose);
      bgOpacityDock.addEventListener('pointerleave', scheduleBgOpacityDockClose);
    }
    document.addEventListener('click', e => {
      const closeDrawerBtn = e.target.closest('[data-close-drawer]');
      if (closeDrawerBtn) { ui.drawerScroll = $('.drawer-scroll')?.scrollTop || 0; closeDrawer(); return; }
      if (e.target.closest('[data-drawer-back]')) { backDrawer(); return; }
      if (e.target.classList.contains('modal-backdrop')) { closeModal(); return; }
      if (e.target.closest('[data-close-modal]')) { closeModal(); return; }
      const externalWikiLink = e.target.closest('a[href][target="_blank"]');
      if (externalWikiLink) {
        let wikiUrl = '';
        try {
          const parsed = new URL(externalWikiLink.getAttribute('href'), location.href);
          if (parsed.protocol === 'https:' && parsed.hostname.toLowerCase() === 'www.eftarkov.com') wikiUrl = parsed.href;
        } catch (err) {}
        if (wikiUrl) { e.preventDefault(); openWikiInBrowser(wikiUrl); return; }
      }
      if (e.target.closest('[data-stash-save]')) { saveStashColors(false); return; }
      if (e.target.closest('[data-stash-reset]')) { saveStashColors(true); return; }
      const mouseBtn = e.target.closest('[data-mouse-action]');
      if (mouseBtn) { checkMouseForm(mouseBtn.closest('[data-map-mouse]'), mouseBtn.dataset.mouseAction); return; }
      const hotkeySaveBtn = e.target.closest('[data-hotkey-save]');
      if (hotkeySaveBtn) { saveHotkeyFromForm(false, hotkeySaveBtn.closest('[data-hotkey-binding]')?.dataset.hotkeyBinding || 'lock'); return; }
      const hotkeyDefaultBtn = e.target.closest('[data-hotkey-default]');
      if (hotkeyDefaultBtn) { saveHotkeyFromForm(true, hotkeyDefaultBtn.closest('[data-hotkey-binding]')?.dataset.hotkeyBinding || 'lock'); return; }

      const mapPick = e.target.closest('[data-map-pick]');
      if (mapPick) { switchWikiMap(mapPick.dataset.mapPick); return; }
      const mapLabelListToggle = e.target.closest('[data-map-label-list-toggle]');
      if (mapLabelListToggle) {
        setMapLabelListOpen(!ui.mapLabelListOpen);
        return;
      }
      const mapFloorBtn = e.target.closest('[data-map-floor]');
      if (mapFloorBtn) {
        switchWikiMapFloor(mapFloorBtn.dataset.mapFloor);
        return;
      }
      const raidFloorBtn = e.target.closest('[data-raid-floor-step]');
      if (raidFloorBtn) {
        if (raidFloorBtn.disabled) return;
        const mv = ensureMapView();
        const map = WIKI_MAP_BY_ID[mv.mapId];
        if (!map) return;
        const step = Number(raidFloorBtn.dataset.raidFloorStep);
        const currentIndex = map.floors.findIndex(f => f.key === mv.floorKey);
        const nextIndex = currentIndex + step;
        if (currentIndex < 0 || !Number.isFinite(step) || nextIndex < 0 || nextIndex >= map.floors.length) return;
        switchWikiMapFloor(map.floors[nextIndex].key);
        const sameDirection = document.querySelector('.raid-floor-switch [data-raid-floor-step="' + step + '"]');
        const oppositeDirection = document.querySelector('.raid-floor-switch [data-raid-floor-step="' + (-step) + '"]');
        const focusTarget = sameDirection && !sameDirection.disabled ? sameDirection : oppositeDirection;
        if (focusTarget && !focusTarget.disabled) focusTarget.focus({ preventScroll: true });
        return;
      }
      const mapZoomBtn = e.target.closest('[data-map-zoom]');
      if (mapZoomBtn) { zoomMapByButton(mapZoomBtn.dataset.mapZoom); return; }
      if (e.target.closest('[data-map-fit]')) { fitMapToViewport(); return; }
      if (e.target.closest('[data-map-locate-self]')) { focusMapOnPlayer(); return; }
      if (e.target.closest('[data-stash-time-save]')) {
        const sel=$('[data-stash-timed]'), input=$('[data-stash-seconds]'), btn=$('[data-stash-time-save]');
        if (!input.reportValidity()) return;
        const timed=sel.value==='1', seconds=timed?Number(input.value):(ui.helper?.stashSeconds||10);
        btn.disabled=sel.disabled=input.disabled=true;
        fetch('/api/stash-time',{method:'POST',body:sel.value+','+seconds}).then(r=>r.json()).then(data=>{
          if(!data.ok) throw Error();
          Object.assign(ui.helper,{stashTimed:timed,stashSeconds:seconds});
          input.value=seconds;
          showToast(timed?'仓库标价将在 '+seconds+' 秒后消失':'仓库标价已设为按键关闭');
        }).catch(()=>showToast('保存失败，请检查助手连接。',{type:'danger'})).finally(()=>{
          btn.disabled=sel.disabled=false;input.disabled=!timed;
        });
        return;
      }
      const capture=e.target.closest('[data-story-capture]');
      if (capture) {
        if(storyBusy||capture.disabled)return;
        if(ui.helper?.screenshotActive)stopStoryCapture();
        else {
          storyMessage='';capture.disabled=true;
          helperStartScreenshots().finally(refreshStoryCapture);
        }
        return;
      }
      if(e.target.closest('[data-reset-plot]')){
        const input=$('#plot-color');input.value=defaultState().plotColor;
        input.dispatchEvent(new Event('input',{bubbles:true}));return;
      }
      if(e.target.closest('[data-reset-story]')){
        const input=$('#story-color');input.value=defaultState().storyColor;
        input.dispatchEvent(new Event('input',{bubbles:true}));return;
      }
      if (e.target.closest('[data-reset-priority]')) {
        const input = $('#priority-color');
        input.value = defaultState().priorityColor;
        setPriorityColor(input.value);
        return;
      }
      const priority = e.target.closest('[data-priority]');
      if (priority) {
        const id = priority.dataset.priority;
        if (!isAccepted(id)) return;
        const selected = state.priority[state.mode];
        if (selected[id]) delete selected[id]; else selected[id] = true;
        const top = $('.raid-task-list')?.scrollTop || 0;
        saveState();
        renderAll();
        if ($('.raid-task-list')) $('.raid-task-list').scrollTop = top;
        return;
      }
      if (e.target.closest('[data-priority-switch]')) {
        ui.priorityOnly = !ui.priorityOnly;
        renderRaidFocusSidebar();
        return;
      }
      if (e.target.closest('[data-open-priority]')) {
        ui.priorityOnly = true;
        toggleRaidSidebar();
        return;
      }
      if (e.target.closest('[data-toggle-raid-sidebar],[data-open-raid-deferred]')) ui.priorityOnly = false;
      if (e.target.closest('[data-open-raid-deferred]')) {
        if (!ui.raidFocus) return;
        ui.raidSidebarCollapsed = false;
        ui.raidExpandedTaskIds = [];
        renderAll();
        return;
      }
      if (e.target.closest('[data-toggle-raid-sidebar]')) { toggleRaidSidebar(); return; }
      const raidTaskToggle = e.target.closest('[data-raid-task-toggle]');
      if (raidTaskToggle) { toggleRaidTaskDetail(raidTaskToggle.dataset.raidTaskToggle); return; }
      const raidTaskBox = e.target.closest('.raid-task[data-raid-task]');
      if (raidTaskBox && !e.target.closest('a,button,input,label')) { toggleRaidTaskDetail(raidTaskBox.dataset.raidTask); return; }
      if (e.target.closest('[data-exit-raid-focus]')) { toggleRaidFocusManually(); return; }
      const mapMarkerEl = e.target.closest('[data-map-marker]');
      if (mapMarkerEl) {
        const marker = findWikiMapMarker(mapMarkerEl.dataset.mapMarker);
        if (marker && storyLinks(marker).length) {
          const [chapter,step] = activeStoryLinks(marker)[0] || storyLinks(marker)[0];
          openWikiInBrowser(currentTasks()[chapter].wiki+(/^[0-9a-f]{24}$/.test(step)?'#obj-'+step:''));
          return;
        }
        if (marker && marker.tid) { openWikiMapMarkerTask(marker); return; }
        if (!ui.raidFocus) selectWikiMapMarker(mapMarkerEl.dataset.mapMarker);
        return;
      }
      if (e.target.closest('[data-map-current-tasks-off]')) {
        ui.mapCurrentTasksOnly = false;
        if (ui.mapView) ui.mapView.selectedId = null;
        renderMapOverlays();
        return;
      }

      const openProfile = e.target.closest('[data-open-profile]'); if (openProfile) { openProfileModal(); return; }
      if (e.target.closest('#profile-btn')) { openProfileModal(); return; }
      const zoom = e.target.closest('.tutorial-zoom');
      if (zoom) {
        const preview = document.createElement('dialog');
        preview.className = 'tutorial-preview';
        preview.setAttribute('aria-label', '配图预览');
        const close = document.createElement('button');
        close.type = 'button';
        close.textContent = '关闭大图 ×';
        preview.append(close, zoom.querySelector('img').cloneNode());
        preview.addEventListener('click', () => preview.close());
        preview.addEventListener('close', () => preview.remove(), {once:true});
        document.body.append(preview);
        preview.showModal();
        return;
      }
      if (e.target.closest('#tutorial-btn')) { openTutorialModal(); return; }
      const tutorialTopic = e.target.closest('[data-tutorial-topic]');
      if (tutorialTopic) {
        const tutorialIndex = TUTORIAL_TOPICS.findIndex(item => item.id === tutorialTopic.dataset.tutorialTopic);
        if (tutorialIndex >= 0) setTutorialIndex(tutorialIndex);
        return;
      }
      if (e.target.closest('[data-tutorial-prev]')) { setTutorialIndex(ui.tutorialIndex - 1); return; }
      if (e.target.closest('[data-tutorial-next]')) {
        if (ui.tutorialIndex >= TUTORIAL_TOPICS.length - 1) closeModal();
        else setTutorialIndex(ui.tutorialIndex + 1);
        return;
      }
      if (e.target.closest('#helper-shot-clear-btn')) { helperClearScreenshots(); return; }
      if (e.target.closest('[data-select-screenshot-dir]')) { performPathAction('select', 'screenshot'); return; }
      if (e.target.closest('[data-auto-screenshot-dir]')) { performPathAction('auto', 'screenshot'); return; }
      if (e.target.closest('[data-select-log-dir]')) { performPathAction('select', 'log'); return; }
      if (e.target.closest('[data-auto-log-dir]')) { performPathAction('auto', 'log'); return; }
      if (e.target.closest('[data-open-path-check]')) { openPathCheckModal(); return; }
      if (e.target.closest('[data-path-recheck]')) {
        refreshHelperStatus().then(() => {
          updatePathHealthUI();
          if (ui.modal === 'pathCheck') {
            if (!pathHealthIssues().length) {
              closeModal();
              showToast('路径检查通过，可以正常使用', { type: 'success', duration: 5500 });
            } else renderModal();
          }
        });
        return;
      }
      if (e.target.closest('[data-save-price-display]')) { savePriceDisplayFromForm(); return; }
      if (e.target.closest('[data-reset-price-display]')) { savePriceDisplaySetting(1000); return; }
      if (e.target.closest('#helper-lock-btn')) { helperLock(); return; }
      if (e.target.closest('#helper-sync-btn')) { helperToggleSync(); return; }
      if (e.target.closest('#helper-sync-now-btn')) { pullHelperLogs(true); return; }
      const openTaskEl = e.target.closest('[data-open-task]');
      if (openTaskEl) {
        const fromDrawer = !!openTaskEl.closest('.drawer');
        if (fromDrawer) ui.drawerScroll = $('.drawer-scroll')?.scrollTop || 0;
        openTask(openTaskEl.dataset.openTask, fromDrawer);
        return;
      }
      const trackEl = e.target.closest('[data-track-id]');
      if (trackEl) { toggleTracked(trackEl.dataset.trackId); return; }
      if (e.target.closest('[data-drawer-done]')) { const id = ui.drawerId; if (id) { ui.drawerScroll = $('.drawer-scroll')?.scrollTop || 0; toggleDone(id); } return; }
      if (e.target.closest('[data-drawer-fail]')) { const id = ui.drawerId; if (id) { ui.drawerScroll = $('.drawer-scroll')?.scrollTop || 0; toggleFailed(id); } return; }
      if (e.target.closest('[data-drawer-fail]')) { return; }
      if (e.target.closest('[data-save-profile]')) { return; } // handled by form submit
      if (e.target.closest('[data-export]')) { exportProgress(); return; }
      if (e.target.closest('[data-import]')) { const f = $('#import-file'); if (f) f.click(); return; }
      if (e.target.closest('[data-reset-mode]')) { resetCurrentMode(); return; }
      if (e.target.closest('[data-copy-list]')) { copyPackList(); return; }
      const packItemToggle = e.target.closest('[data-pack-item-toggle]');
      if (packItemToggle) { togglePackItem(packItemToggle.dataset.packItemToggle); return; }
      if (e.target.closest('[data-pack-all]')) { setAllPack(true); return; }
      if (e.target.closest('[data-pack-clear]')) { setAllPack(false); return; }
      const secAll = e.target.closest('[data-pack-section-all]'); if (secAll) { setPackSectionAll(secAll.dataset.packSectionAll); return; }

      const modeBtn = e.target.closest('[data-mode]');
      if (modeBtn && modeBtn.closest('#mode-switch')) {
        if (state.mode !== modeBtn.dataset.mode) {
          state.mode = modeBtn.dataset.mode; ui.filters.status = 'all'; syncFilterControls(); ui.limit = 40; ui.drawerId = null; ui.drawerStack = []; ui.drawerHidden = false;
          saveState(); recompute(); renderAll();
        }
        return;
      }
      const tabBtn = e.target.closest('[data-tab]');
      if (tabBtn) {
        state.tab = tabBtn.dataset.tab; saveState(); renderAll();
        if (state.tab === 'quests') $('#search-input').focus({ preventScroll: true });
        window.scrollTo({ top: 0, behavior: 'smooth' });
        return;
      }
      const mapBtn = e.target.closest('[data-map]');
      if (mapBtn) {
        const key = mapBtn.dataset.map;
        if (key === 'all' || MAP_BY_KEY[key]) { state.maps[state.mode] = key; saveState(); recompute(); renderAll(); }
        return;
      }
      if (e.target.closest('#brand-link')) { e.preventDefault(); state.tab = 'prep'; saveState(); renderAll(); window.scrollTo({ top: 0, behavior: 'smooth' }); return; }
      if (e.target.closest('#focus-mode-toggle')) { enterRaidFocusManually(); return; }
      if (e.target.closest('#empty-clear-btn')) { resetFilters(); $('#search-input').focus(); return; }
      if (e.target.closest('#clear-filters-btn')) { resetFilters(); return; }
      const mobileFilterBtn = e.target.closest('#mobile-filter-btn');
      if (mobileFilterBtn) { openFiltersOnMobile(); return; }
      if (e.target.closest('#load-more-btn')) { ui.limit += 40; renderTaskList(); return; }
      if (e.target.closest('#filters-toggle')) { toggleFiltersMobile(); return; }
    });

    document.addEventListener('change', e => {
      if (e.target.matches('[data-story-step]')) {
        const id = e.target.dataset.storyStep, done = state.storySteps[state.mode];
        if (e.target.checked) done[id] = true; else delete done[id];
        // Keep the scope of the last screenshot when its final visible step is checked.
        afterMutation(); return;
      }
      if (e.target.matches('[data-stash-timed]')) {
        $('[data-stash-seconds]').disabled=e.target.value==='0';
        return;
      }
      if (e.target.matches('[data-raid-auto]')) {
        const input = e.target, on = input.checked;
        input.disabled = true;
        fetch('/api/raid-auto', {method:'POST',body:on?'1':'0'}).then(r=>r.json()).then(data=>{
          if (!data.ok) throw Error();
          ui.helper.raidAuto = on;
        }).catch(()=>{ input.checked = !on; showToast('战局自动专注设置保存失败',{type:'danger'}); }).finally(()=>{input.disabled=false;});
        return;
      }
      if (e.target.matches('[data-close-mode]')) { saveCloseSetting(e.target); return; }
      if (e.target.matches('[data-recovery-toggle]')) { saveRecoverySetting(e.target); return; }
      if (e.target.matches('[data-map-button]')) { checkMouseForm(e.target.closest('[data-map-mouse]')); return; }
      const keyError = e.target.closest('[data-hotkey-binding]')?.querySelector('[data-hotkey-error]');
      if (keyError) keyError.hidden = true;
      const deferBox = e.target.closest && e.target.closest('[data-defer-toggle]');
      if (deferBox) { setTaskDeferred(deferBox.dataset.deferToggle, deferBox.checked); return; }
      if (e.target.id === 'helper-auto-clean-select') { changeAutoCleanSetting(e.target.value); return; }
      if (e.target.id === 'map-view-select') { switchWikiMap(e.target.value); return; }
      if (e.target.id === 'map-current-tasks-filter') {
        const mv = ensureMapView();
        ui.mapCurrentTasksOnly = !!e.target.checked;
        mv.selectedId = null;
        renderMapOverlays();
        return;
      }
      if (e.target.id === 'map-categories-all') {
        const mv = ensureMapView();
        const map = WIKI_MAP_BY_ID[mv.mapId];
        if (!map) return;
        mv.categories = e.target.checked ? mapCategoryRows(map).map(row => row.id) : [];
        mv.selectedId = null;
        renderMapOverlays();
        return;
      }
      const mapCategoryGroup = e.target.closest('[data-map-category-group]');
      if (mapCategoryGroup) {
        const mv = ensureMapView();
        const map = WIKI_MAP_BY_ID[mv.mapId];
        if (!map) return;
        const categories = new Set(Array.isArray(mv.categories) ? mv.categories : []);
        mapCategoryRows(map).filter(row => row.group === mapCategoryGroup.dataset.mapCategoryGroup).forEach(row => {
          if (mapCategoryGroup.checked) categories.add(row.id); else categories.delete(row.id);
        });
        mv.categories = mapCategoryRows(map).map(row => row.id).filter(id => categories.has(id));
        mv.selectedId = null;
        renderMapOverlays();
        return;
      }
      const mapCategoryChk = e.target.closest('[data-map-category]');
      if (mapCategoryChk) {
        const mv = ensureMapView();
        const map = WIKI_MAP_BY_ID[mv.mapId];
        if (!map) return;
        const categories = new Set(Array.isArray(mv.categories) ? mv.categories : []);
        if (mapCategoryChk.checked) categories.add(mapCategoryChk.dataset.mapCategory);
        else categories.delete(mapCategoryChk.dataset.mapCategory);
        mv.categories = mapCategoryRows(map).map(row => row.id).filter(id => categories.has(id));
        mv.selectedId = null;
        renderMapOverlays();
        return;
      }
      const mapLabelChk = e.target.closest('[data-map-label-id]');
      if (mapLabelChk) {
        const mv = ensureMapView();
        const chosen = mapLabelChoiceSet(mv.mapId);
        const labelId = String(mapLabelChk.dataset.mapLabelId);
        if (mapLabelChk.checked) chosen[labelId] = true; else delete chosen[labelId];
        saveMapLabelSelections();
        const item = mapLabelChk.closest('.map-label-item');
        if (item) item.classList.toggle('is-checked', mapLabelChk.checked);
        renderMapOverlays(true);
        return;
      }
      if (e.target.id === 'map-labels-toggle') {
        const mv = ensureMapView();
        const map = WIKI_MAP_BY_ID[mv.mapId];
        if (!map) return;
        const chosen = mapLabelChoiceSet(mv.mapId);
        mapLabelMarkers(map, mv).forEach(m => {
          const labelId = String(m.id);
          if (e.target.checked) chosen[labelId] = true; else delete chosen[labelId];
        });
        saveMapLabelSelections();
        renderMapOverlays();
        return;
      }
      const doneChk = e.target.closest('[data-done-toggle]');
      if (doneChk) { toggleDone(doneChk.dataset.doneToggle, doneChk.checked); return; }
      const packChk = e.target.closest('[data-pack-check]');
      if (packChk) { togglePackCheck(packChk.dataset.packCheck, packChk.checked); return; }
      const importFile = e.target.closest('#import-file');
      if (importFile) { handleImportFile(importFile.files && importFile.files[0]); importFile.value = ''; return; }
      if (e.target.id === 'filter-core') { ui.filters.core = e.target.checked; ui.limit = 40; renderTaskList(); return; }
      if (e.target.id === 'filter-kappa') { ui.filters.kappa = e.target.checked; ui.limit = 40; renderTaskList(); return; }
      if (e.target.id === 'filter-keys') { ui.filters.keys = e.target.checked; ui.limit = 40; renderTaskList(); return; }
      if (e.target.id === 'filter-items') { ui.filters.items = e.target.checked; ui.limit = 40; renderTaskList(); return; }
      if (e.target.id === 'filter-map') {
        ui.filters.mapOnly = e.target.checked;
        ui.limit = 40; renderTaskList(); return;
      }
      if (e.target.id === 'status-select') { ui.filters.status = e.target.value; ui.limit = 40; renderTaskList(); return; }
      if (e.target.id === 'trader-select') { selectQuestTrader(e.target.value); return; }
      if (e.target.id === 'sort-select') { ui.filters.sort = e.target.value; ui.limit = 40; renderTaskList(); return; }
    });

    const searchEl = $('#search-input');
    if (searchEl) searchEl.addEventListener('input', () => { ui.filters.search = searchEl.value; ui.limit = 40; renderTaskList(); });

    document.addEventListener('input', e => {
      if(e.target.id==='story-color'||e.target.id==='plot-color'){
        state[e.target.id==='story-color'?'storyColor':'plotColor']=e.target.value;saveState();
        if(state.tab==='maps')renderMapOverlays(true);
        return;
      }
      if (e.target.id === 'priority-color') { setPriorityColor(e.target.value); return; }
      if (e.target.matches?.('[data-stash-color]')) { previewStashColor(e.target); return; }
      if (e.target && e.target.matches && e.target.matches('[data-bg-opacity-range]')) {
        setBackgroundOpacityFromSlider(e.target.value);
        return;
      }
      if (e.target && e.target.id === 'map-search-input') {
        const mv = ensureMapView(); mv.query = e.target.value; mv.selectedId = null;
        renderMapOverlays();
      }
    });

    document.addEventListener('click', e => {
      const categoryFilter = $('#map-category-filter');
      if (categoryFilter && categoryFilter.open && !e.target.closest('#map-category-filter')) categoryFilter.open = false;
    });
    document.addEventListener('pointerout', e => {
      // In positioning mode every open list behaves like the raid task detail:
      // leaving the panel starts a 3 second grace timer. Re-entering within
      // that time cancels the timer; otherwise the list folds.
      if (!document.body.classList.contains('raid-focus') || !(e.target instanceof Element)) return;
      const to = e.relatedTarget instanceof Node ? e.relatedTarget : null;
      const categoryFilter = e.target.closest('#map-category-filter');
      if (categoryFilter && categoryFilter.open && !(to && categoryFilter.contains(to))) {
        scheduleFocusListCollapse('category', function () {
          if (categoryFilter.isConnected && categoryFilter.open) categoryFilter.open = false;
        });
      }
      const labelPanel = e.target.closest('#map-label-panel');
      if (labelPanel && ui.mapLabelListOpen && !(to && labelPanel.contains(to))) {
        scheduleFocusListCollapse('label', function () {
          if (labelPanel.isConnected && labelPanel === $('#map-label-panel') && ui.mapLabelListOpen) setMapLabelListOpen(false);
        });
      }
    });
    document.addEventListener('pointerover', e => {
      if (!document.body.classList.contains('raid-focus') || !(e.target instanceof Element)) return;
      if (e.target.closest('#map-category-filter')) cancelFocusListCollapse('category');
      if (e.target.closest('#map-label-panel')) cancelFocusListCollapse('label');
      if (e.target.closest('#raid-task-sidebar')) cancelFocusListCollapse('raidSidebar');
    });

    document.addEventListener('wheel', e => {
      if (state.tab !== 'maps' || !ui.mapView) return;
      if (!e.target.closest || !e.target.closest('#map-viewport')) return;
      e.preventDefault();
      if (ui.helper?.locked) return;
      zoomMapAt(e.clientX, e.clientY, e.deltaY < 0 ? 1.15 : 1 / 1.15);
    }, { passive: false });

    // Keep only accumulated motion while the native window is catching up.
    let pendingMotion = null, moving = false;
    async function flushMotion() {
      if (moving || !pendingMotion) return;
      const motion = pendingMotion;
      pendingMotion = null;
      if (ui.helper?.locked || !ui.raidFocus) return;
      moving = true;
      try {
        const res = await fetch('/api/window-move', {method:'POST', headers:{'Content-Type':'application/json'},
          body:JSON.stringify({...motion, outerWidth:window.outerWidth})});
        if (!res.ok) throw Error((await res.json()).error);
      } catch (err) {
        pendingMotion = null;
        endMapDrag();
        showToast(err.message || '无法移动窗口', {type:'danger'});
      } finally {
        moving = false;
        if (pendingMotion) requestAnimationFrame(flushMotion);
      }
    }
    function queueMotion(dx,dy) {
      if (!dx && !dy) return;
      if (!pendingMotion) {
        pendingMotion = {dx:0,dy:0};
        requestAnimationFrame(flushMotion);
      }
      pendingMotion.dx += dx;
      pendingMotion.dy += dy;
    }
    function circlePoint(e,vp) {
      if (!ui.raidFocus || !ui.raidMapOnly || !vp) return null;
      const rect = vp.getBoundingClientRect();
      const x = e.clientX - rect.left - rect.width/2, y = e.clientY - rect.top - rect.height/2;
      const radius = Math.hypot(x/circleScale(),y);
      if (radius < rect.height/2 - 14) return null;
      return {cx:e.screenX-x, cy:e.screenY-y, radius,
        cursor:['ew','nwse','ns','nesw'][(Math.round(Math.atan2(y,x/circleScale())*4/Math.PI)+4)%4]+'-resize'};
    }
    let blockClick = false;
    document.addEventListener('click', e => {
      if (blockClick && e.detail) { e.preventDefault(); e.stopImmediatePropagation(); blockClick = false; }
    }, true);
    for (const type of ['contextmenu','auxclick']) document.addEventListener(type, e => {
      if (ui.raidFocus && e.target.closest?.('#map-viewport,[data-window-drag]')) e.preventDefault();
    });
    document.addEventListener('pointerdown', e => {
      blockClick = false;
      if (state.tab !== 'maps' || !ui.mapView || ui.mapDrag || ui.helper?.locked) return;
      const vp = e.target.closest?.('#map-viewport');
      const handle = ui.raidFocus && e.target.closest?.('[data-window-drag]');
      if (!vp && !handle) return;
      const marker = e.target.closest('[data-map-marker]');
      if (!marker && e.target.closest('button,a,input,select,textarea')) return;
      const edge = circlePoint(e,vp);
      const [pan,move,size] = mouseButtons();
      let mode;
      if (!ui.raidFocus) {
        if (e.button !== 0 || marker) return;
        mode = 'pan';
      } else if (edge && e.button === size) mode = 'resize';
      else if (e.button === move) mode = 'move';
      else if (vp && e.button === pan) mode = 'pan';
      else return;
      if (mode !== 'pan' && !helperAvailable()) return;
      e.preventDefault();
      const target = marker || vp || handle;
      ui.mapDrag = {pointerId:e.pointerId, target, mode, edge, focus:ui.raidFocus, circle:ui.raidMapOnly,
        lastX:e.screenX,lastY:e.screenY,startDiameter:vp?.clientWidth};
      try { target.setPointerCapture(e.pointerId); } catch {}
    });
    document.addEventListener('pointermove', e => {
      const d = ui.mapDrag;
      if (!d) {
        const vp = e.target.closest?.('#map-viewport');
        if (vp) vp.style.cursor = circlePoint(e,vp)?.cursor || '';
        return;
      }
      if (e.pointerId !== d.pointerId) return;
      if (!ui.mapView || ui.helper?.locked || d.focus !== ui.raidFocus || d.circle !== ui.raidMapOnly) return endMapDrag();
      const dx = Math.round(e.screenX-d.lastX), dy = Math.round(e.screenY-d.lastY);
      if (!d.started && Math.hypot(dx,dy) < 3) return;
      d.started = true;
      d.target.classList.add('is-dragging');
      d.lastX += dx; d.lastY += dy;
      if (d.mode === 'resize') {
        const r = Math.hypot((e.screenX-d.edge.cx)/circleScale(),e.screenY-d.edge.cy);
        const limit = Math.min(innerWidth,innerHeight) - 12;
        const size = Math.min(limit, Math.max(160, Math.round(d.startDiameter + 2*(r-d.edge.radius))));
        d.lastDiameter=size;
        setCircleDiameter(size);
        centerResizedCircle(ui.mapView, $('#map-viewport'));
      } else if (d.mode === 'move') queueMotion(dx,dy);
      else {
        ui.mapView.panX += dx/circleScale();
        ui.mapView.panY += dy;
        ui.mapView.autoFit = false;
        applyMapTransform();
      }
    });
    function endMapDrag(e) {
      const drag = ui.mapDrag;
      if (!drag || (e && e.pointerId !== drag.pointerId)) return;
      ui.mapDrag = null;
      if (drag.started && drag.mode === 'resize' && ui.raidMapOnly) {
        const diameter=drag.lastDiameter;
        if (diameter>=160) {
          try { localStorage.setItem(circleStorageKey,String(diameter)); } catch {}
          if(ui.helper)ui.helper.circleDiameter=diameter;
          fetch('/api/circle-diameter',{method:'POST',body:String(diameter),keepalive:true}).catch(()=>{});
        }
      }
      blockClick = !!drag.started;
      try { drag.target.releasePointerCapture(drag.pointerId); } catch {}
      drag.target.classList.remove('is-dragging');
    }
    for (const type of ['pointerup','pointercancel','lostpointercapture']) document.addEventListener(type,endMapDrag);
    window.addEventListener('blur', () => endMapDrag());

    function centerResizedCircle(mv,vp) {
      if (!mv?.circleSize || !vp?.clientWidth || !vp.clientHeight) return;
      const [w,h] = mv.circleSize;
      mv.panX += (vp.clientWidth-w)/2;
      mv.panY += (vp.clientHeight-h)/2;
      mv.fitScale *= Math.min(vp.clientWidth,vp.clientHeight)/Math.max(1,Math.min(w,h));
      applyMapTransform();
    }

    window.addEventListener('resize', () => {
      if (state.tab !== 'maps' || !ui.mapView) return;
      clearTimeout(ui.mapResizeTimer);
      const mv = ui.mapView, vp = $('#map-viewport');
      if (ui.raidFocus && ui.raidMapOnly && mv.circleSize && vp?.clientWidth && vp.clientHeight) {
        centerResizedCircle(mv,vp);
        ui.mapResizeTimer = setTimeout(() => { ui.focusFrameDirty = true; syncFocusWindowOpacity(); },140);
        return;
      }
      ui.mapResizeTimer = setTimeout(() => {
        if (ui.raidFocus) { ui.focusFrameDirty = true; syncFocusWindowOpacity(); }
        if (state.tab === 'maps' && ui.mapView) {
          fitMapToViewport();
          if (playerFixOnCurrentView(ui.mapView)) focusMapOnPlayer();
        }
      }, 140);
    });

    document.addEventListener('toggle', e => {
      const details = e.target;
      if (details && details.classList && details.classList.contains('pack-extra-details')) ui.packExtraOpen = details.open;
    }, true);
    document.addEventListener('keydown', e => {
      if ($('.tutorial-preview[open]')) return;
      if (e.key === 'Escape') {
        if (ui.modal) { closeModal(); return; }
        if (ui.drawerId) { ui.drawerScroll = $('.drawer-scroll')?.scrollTop || 0; closeDrawer(); return; }
        if (ui.raidFocus) { e.preventDefault(); suppressRaidAutoFocusForCurrentRaid(); exitRaidFocus(); return; }
        return;
      }
      if (e.key === 'Tab') { trapFocus(e); return; }
      if (e.key === 'Enter' && e.target && e.target.id === 'price-display-seconds') { e.preventDefault(); savePriceDisplayFromForm(); return; }
      const roleBtn = e.target.closest('[role="button"][data-open-task]');
      if (roleBtn && (e.key === 'Enter' || e.key === ' ')) {
        e.preventDefault(); const fromDrawer = !!roleBtn.closest('.drawer'); if (fromDrawer) ui.drawerScroll = $('.drawer-scroll')?.scrollTop || 0;
        openTask(roleBtn.dataset.openTask, fromDrawer);
      }
    });
  }
  function trapFocus(e) {
    const scope = ui.modal ? $('.modal-card') : (ui.drawerId ? $('.drawer') : null);
    if (!scope) return;
    const nodes = Array.from(scope.querySelectorAll('a[href], button:not([disabled]), input:not([disabled]):not([type="hidden"]), select:not([disabled]), textarea, [tabindex]:not([tabindex="-1"])')).filter(el => el.getClientRects().length > 0);
    if (!nodes.length) return;
    const first = nodes[0], last = nodes[nodes.length - 1];
    if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
    else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
  }
  function selectQuestTrader(id) {
    ui.filters.trader = id;
    $('#trader-select').value = id;
    ui.limit = 40;
    renderTaskList();
  }
  function initFilterControls() {
    const picker = $('#trader-picker');
    picker.innerHTML = DATA.traders.filter(t=>t.id!=='story').map(t => `<button type="button" class="trader-choice"
      data-quest-trader="${esc(t.id)}" aria-pressed="false" title="查看 ${esc(t.n)} 的任务，再点一次取消选择">
      ${traderAvatar(t.id)}<span>${esc(t.n)}</span>
    </button>`).join('');
    picker.addEventListener('click', e => {
      const choice = e.target.closest('[data-quest-trader]');
      if (!choice) return;
      const id = choice.dataset.questTrader;
      selectQuestTrader(ui.filters.trader === id ? '' : id);
    });
    const sel = $('#trader-select');
    if (sel) {
      sel.innerHTML = '<option value="">全部商人</option>' + DATA.traders.filter(t=>t.id!=='story').map(t => `<option value="${esc(t.id)}">${esc(t.n)}</option>`).join('');
    }
    syncFilterControls();
    $('#results-map-hint')?.replaceChildren();
  }
  function toggleFiltersMobile() {
    const box = $('#filters'), btn = $('#filters-toggle');
    if (!box) return;
    const open = box.classList.toggle('is-open');
    if (btn) btn.setAttribute('aria-expanded', String(open));
  }
  function openFiltersOnMobile() {
    const box = $('#filters'), btn = $('#filters-toggle');
    if (!box) return;
    box.classList.add('is-open');
    if (btn) btn.setAttribute('aria-expanded', 'true');
    box.scrollIntoView({ behavior: 'smooth', block: 'start' });
  }

  /* ------------------------------------------------------------------------
     Boot
     ------------------------------------------------------------------------ */
  function init() {
    initFilterControls();
    bindStaticEvents();
    recompute();
    renderAll();
    detectHelper();
  }
  init();
})();
