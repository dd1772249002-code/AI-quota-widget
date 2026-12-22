# Win11 额度小条

显示 ChatGPT 登录的 Codex **订阅限额剩余百分比**，以及 DeepSeek **API 账户余额**。不发送模型请求。

这是独立置顶浮窗，默认在主屏任务栏左侧天气右边，与天气并行；**不是原生 Windows Widgets 按钮替换，也不是 Win+W 卡片**。已检查的官方 SDK 文档没有提供将天气入口任意替换为额度文字的接口。本程序不修改系统天气设置、不注入 Explorer。

## 主题与用量

- 默认「透明圆环」左侧是 Codex 5h 剩余百分比，右侧是 DeepSeek 当前余额占今日已采样最高余额的比例。浮窗仅保留图标与圆环，百分比请单击查看。浅白轨道代表 100%，白弧表示剩余。优先显示人民币，否则使用首个币种。Codex 5h 剩余低于 20% 或 DeepSeek 人民币余额低于 4 元时，对应圆环变红。缺数据时只显示淡色底圈。旧版记录从最近一次余额继续追踪峰值。右键 → 主题 → 单色刻度可恢复双周期文字。主题保存到本地 theme.txt。
- 单击打开黑底彩色详情。Codex 两条进度各自按剩余比例连续变色，60% 及以上为绿，40% 为橙，20% 及以下为红。5h 显示距重置的时间，7d 显示本地重置日期和时间。完整详情保留查询状态。点击右上角 ×、按 Esc 或点击外部关闭。
- DeepSeek 按本地自然日、分币种累计相邻成功采样的余额下降。蓝条比例为今日累计 ÷（今日累计 + 当前非负余额）。首次采样前、两次采样之间被充值抵消的支出无法还原，赠金到期也可能算作下降。更换密钥后重建基线。
- %LOCALAPPDATA%/QuotaWidget/daily-usage.json 保存当日日期、密钥指纹、最近余额、最高余额和累计下降值，供同日重启续算。清除密钥不会移除此统计文件。

## 使用

1. 双击 `start.cmd`，使用系统 .NET Framework 编译后启动，无需下载依赖。也可在 PowerShell 运行 `$exe = ./build.ps1; Start-Process -FilePath $exe`。构建脚本返回本次生成的完整路径；已有 EXE 正在运行时会生成 `bin/QuotaWidget-next-时间戳.exe`，不会强制关闭窗口或丢弃其内存密钥。切换新版前可自行退出旧版，避免同时显示两个小条。
2. Codex 须已通过 ChatGPT 登录。程序依次使用本次运行手选的程序路径、PATH、当前用户 `AppData/Local/OpenAI/Codex/bin` 根目录及一层版本子目录。仅选择实际存在的 `codex.exe`，安装目录候选按文件修改时间降序、路径排序确定，不硬编码版本。即使桌面启动时 PATH 没有 Codex，也会自动发现。若仍失败，右键「Codex 路径 → 选择程序…」，或「Codex 路径 → 恢复自动发现」。手选路径仅存内存。组件通过独立 App Server 读取已有登录状态；本组件不读取或复制认证文件。不支持中转平台余额或 OpenAI API 余额。
3. 右键小条 →「DeepSeek 密钥」→「设置密钥…」，在密码框输入自己的 API Key。默认勾选「保存到本机」，使用 Windows DPAPI **当前用户加密**后保存到 `%LOCALAPPDATA%/QuotaWidget/deepseek.key`，下次正常启动自动读取。可取消勾选以仅本次使用，同时移除旧保存值。右键「清除 DeepSeek 密钥」同时清除内存值和本组件的密文文件。保存/读取失败会给出固定提示，不显示密钥。不要将 Key 发在聊天里。
4. 默认与天气入口间距缩小，起点距任务栏左边 82 DIP。左键拖动可保存位置到 `%LOCALAPPDATA%/QuotaWidget/position.json`，重启恢复并钳制到可见屏幕；「回到天气旁」清除保存位置，按主屏实际缩放恢复默认位置。任务栏隐藏或坐标异常时限制在主屏内。单击后选择「完整详情」查看完整周期、重置时间、余额币种和更新时间。右键可刷新、显示/隐藏、退出。隐藏后可用托盘图标菜单恢复。
5. 右键「开机自启动」可开关当前用户登录启动，仅管理 `HKCU/Software/Microsoft/Windows/CurrentVersion/Run` 下本组件的 `QuotaWidget` 项。该项只含带引号的当前 EXE 路径，不含密钥。已启用时，新版正常启动会将本组件同目录的旧路径更新到当前 EXE；相同值不重复写入，同名异主值不覆盖。**不要删除当前登记的 EXE**，更换位置后需重新设置自启动。此处“开机”实际指当前用户登录后启动。

新版正常窗口使用当前会话命名 Mutex 防止重复启动，并给出已在运行的提示，不强制关闭已有实例。升级前请先从托盘退出旧窗口；不含 Mutex 的早期版本不会被自动结束。演示、自动烟测及诊断命令不占用该单实例锁。

每 120 秒刷新一次，手动刷新不会重叠查询。Codex 两次协议回复各最多等待 20 秒；DeepSeek HTTP 最多 20 秒。失败时保留上次成功值并标记「过期」，未取得有效值时显示原因，不显示假零。密钥清除或替换后，旧请求返回不会恢复旧数据。

小条使用逐像素透明背景，文字保持不透明并进行灰度抗锯齿，不使用整体透明度淡化文字。背景 alpha 为 1/255，以保留整块区域的拖动和右键命中。行高、内边距和字形按窗口 DPI 测量，取消固定像素 Label 高度；单色刻度主题的 Codex 紧凑显示如 `5h 74% · 7d 56%`，详情保留完整周期和重置时间。文字跟随系统任务栏深浅色（只读 `SystemUsesLightTheme`）：深色白字、浅色深字。每 750 毫秒检查主题和 DPI，并在显示、拖动结束及定时检查时以不激活窗口的方式重申置顶；这不代表能覆盖安全桌面或所有系统窗口。

## 验证

```powershell
./test.ps1                 # 编译、19 项解析/布局/发现/位置/命令格式检查、2 秒演示生命周期检查
./test.ps1 -ProbeCodex     # 额外进行正常与清空 PATH 两次真实 Codex 只读查询
./test.ps1 -Persistence    # 显式 dummy DPAPI 加解密/损坏密文/原子文件测试，只使用 bin 临时夹具
./bin/QuotaWidget.exe --demo   # 显式演示模式，不访问账户
```

演示值带「演示」标记，不代表真实账户。`--self-test`、`--probe-codex` 和 `--probe-codex-no-path` 的输出需通过进程重定向捕获（`test.ps1` 已处理）；这是 Windows GUI 程序。清空 PATH 仅修改探测进程环境，不修改 Windows 环境变量设置。

另提供 `--enable-startup`、`--disable-startup`、`--startup-status` 诊断命令，通过重定向捕获结果；前两项会修改当前用户的本组件自启动项，请仅在需要时执行。正常构建及 `test.ps1` 不启用自启动。`--demo`、`--smoke-test`、`--self-test`、`--test-persistence` 不读取真实保存密钥，不修改真实位置或自启动项。持久化测试只用虚构密钥，不需要真实 Key；若隔离环境文件或 DPAPI 操作失败，应在普通桌面权限下复验。

人工验证：演示模式检查小条是否避开天气及中心图标，透明背景有没有色块；在 100%/150%/200% 缩放检查两行没有垂直裁切；拖动、单击详情、右键刷新、托盘隐藏/恢复/退出。切换系统浅色/深色，检查字体颜色；打开普通窗口及任务栏弹层，检查置顶恢复。正常模式先检查 Codex 详情，再输入 DeepSeek Key，与 DeepSeek 平台余额核对币种及金额。未提供 Key 时只能验证余额解析，不能视为真实 DeepSeek 接口验收通过。断网后检查旧值标记和界面是否仍能操作。

## 数据口径及限制

- Codex 优先读 `rateLimitsByLimitId.codex`，回落 `rateLimits`。剩余值为 `100 - usedPercent`，周期名称取 `windowDurationMins`，不假定所有账户固定为五小时或一周。没有第二窗口则不显示。重置时间换算为本机时间。
- DeepSeek 保留 `balance_infos` 所有币种；紧凑显示人民币 `¥`、美元 `$`，未知币种保留代码，详情区分赠金/充值及完整币种。不可调用状态单独显示。余额不是剩余请求次数，也不是月度预算。
- 浮窗不占用任务栏布局空间，可能与天气、中心应用图标重叠；可手工拖动并保存位置。没有任务栏自动隐藏跟随、全屏避让或多屏停靠保证。DPI 变化会重测文字，但不同屏幕/缩放组合仍需人工验收。任务栏改动、Explorer 重启后可用「回到天气旁」重新定位。
- 只使用本组件专属本地目录与当前用户 Run 项；不修改 Codex 配置、`.env` 或系统天气设置，不安装依赖。尚无原生 Win+W 集成或安装包。
- 查询调用依赖 CLI 当前版本、登录类型、网络及代理；未登录或接口拒绝时显示说明。仅结束本组件自己创建的 App Server，不终止已有 Codex。
- 使用 Windows 自带 .NET Framework 4.x WinForms 和编译器。长文本会横向省略，点击详情可查看完整值。密钥在 .NET 托管内存中，不承诺物理内存即时清零。

圆环图标取自 [OpenAI 官网](https://openai.com/favicon.svg) 和 [DeepSeek 官网](https://www.deepseek.com/favicon.ico)，随程序编译，运行时不下载。

## 官方接口依据

- [Codex App Server](https://learn.chatgpt.com/docs/app-server)：`initialize` → `initialized` → `account/rateLimits/read`。
- [DeepSeek 查询余额](https://api-docs.deepseek.com/zh-cn/api/get-user-balance/)：只调用 `GET https://api.deepseek.com/user/balance`。
- [Windows Widget providers](https://learn.microsoft.com/en-us/windows/apps/develop/widgets/widget-providers)：原生小组件由 Widget host 管理，与本浮窗方案不同。
- [Windows DPAPI / ProtectedData](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.protecteddata?view=netframework-4.8.1)：使用当前用户范围保护本机保存的密钥。
- [Run and RunOnce registry keys](https://learn.microsoft.com/en-us/windows/win32/setupapi/run-and-runonce-registry-keys)：当前用户登录时通过专属 Run 项启动。

## 本次验证记录（2026-10-30）

- Windows 系统 `csc.exe` 构建通过；8 项解析检查及演示窗体启动、自动退出检查通过。
- 普通桌面权限下，真实 Codex 只读额度查询通过，返回当时的 5 小时窗口剩余 74%、7 天窗口剩余 56%；这些是当时快照，运行时会重新查询。
- 隔离执行环境中曾出现 CLI 管道退出（`IOException / 8007006D`）；CLI 临时目录权限可能影响启动。普通桌面查询成功，但尚未证明隔离失败的唯一原因。未通过修改 Codex 配置或代理规避该问题。
- DeepSeek 未提供 API Key，真实账户余额读取未验证；目前验证的是固定响应解析。
- 演示生命周期检查不能替代人工目视验收。天气旁定位、实际缩放、拖动、详情、托盘交互，以及自动隐藏任务栏、全屏、多屏等边界仍需在用户桌面检查。
- 本次界面修订的 14 项自测与透明窗体演示生命周期检查通过；新增 96/144/192 DPI 布局计算、空 PATH 手选路径、空/缺失安装目录检查。逐像素透明、主题切换及置顶的视觉效果仍需人工确认；此记录不把计算测试当作实际桌面截图验收。
- Tester 独立复跑 14 项检查及空 PATH 自动发现检查通过。主线程在普通桌面权限下运行 `--probe-codex-no-path`，真实读取成功，返回当时的 `Codex 5h 65% · 7d 55%`；这是验证时快照。
- Computer Use 已启动新版，进程检查确认其存活；但工具未能定位该 tool-window，因此实际透明背景、主题切换及遮挡后的置顶效果尚未完成目视验收。已有旧版窗口继续保留，以免退出时丢失其内存中的 DeepSeek Key；使用新版前应自行确认并关闭不再需要的旧版，避免重复显示。
- 后续间距/本地保存/自启动修订：19 项自测及演示生命周期通过；显式持久化测试的 dummy DPAPI 往返与损坏密文拒绝通过，隔离环境下 bin 临时文件原子保存/替换阶段报告 `FileNotFoundException`，需普通桌面权限复验。该测试没有读取真实密钥或修改真实自启动；Builder 未实际启用自启动，也未启动正常窗口。
- 主线程随后在普通桌面权限下运行 `test.ps1 -Persistence`，19 项检查、演示生命周期、dummy DPAPI 往返、损坏密文拒绝及原子加密文件保存/替换全部通过。隔离环境写文件失败不需要反复重试，普通桌面复验已完成。
- 主线程使用本次 `bin/QuotaWidget.exe` 执行 `--enable-startup` 和 `--startup-status`，均确认 enabled；只读核对 HKCU Run 的 `QuotaWidget` 项精确引用该已存在的 EXE。尚未实际注销、重新登录，登录后自动出现仍需用户验证。
- 新版尚未保存真实用户 Key。首次切换到新版后，请重新输入一次 DeepSeek Key，并保留「保存到本机」勾选；验证中的 dummy 密钥不会代替真实 Key，也没有从旧进程提取密钥。
