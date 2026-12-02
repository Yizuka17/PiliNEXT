# PiliPiliNEXT

PiliPili 的原生 C# / XAML WinUI 3 移植。当前为 **0.1.35.0 预览版**，按原 Dart 页面树、Controller 与事件逐项迁移，完整功能与交互对齐尚未完成。

历史基线 36db9b2（0.1.12.0）：本机主界面回归 101/101 通过、进程退出码 0，相关视频加载 40 条；修复窗口退出流程。新版本签名安装包及最新其他 UI 场景仍待验证。

本版已重做主导航、推荐卡片、“我的”页、设置分类结构与播放器布局。对应的上游文件、方法及未迁移项记录在 [源码移植映射](docs/source-port-map.json)。原版可执行程序用于对照显示与操作，不作为重新设计的灵感稿。

## 当前可以验证

- 推荐、热门、排行榜、视频搜索，以及返回播放器前的列表状态。
- 导入 PiliPili 账户 JSON，扫码登录，四种账户角色的独立分配。
- 历史、稍后再看、收藏夹及收藏视频、关注列表、基础动态。
- Windows 原生 DASH 分离音视频播放、清晰度、倍速、分集、音量、全屏及画中画。
- App 字体设置（已安装字体、字重、字号与预览）以及 Windows 当前显示器支持的刷新率读取和系统设置入口；字体文件直接导入、全部控件字体一致性和 Android 专属显示模式控制仍非完整移植。
- 点赞详情、社区小站、赛事详情、独立评论区以及动态文字投票的创建/更新与富文本关联；图片投票和原版布局仍待完善。
- 音乐详情（MV、想听、热度、评论和相关视频）、充电排行榜、单播放器 DASH 音轨播放页、网页投稿排序/分区筛选/跳页以及合集和系列列表；音频原版 listener gRPC 列表尚未接入。
- 主题配色（19 种预设、ARGB 自定义、系统强调色）、导航栏启用与排序、空间隐私设置、脱敏日志和动态推荐话题；源设置键兼容，原版调色板算法和完整视觉验收仍待完成。
- 用户舰队、共同关注、我关注的人也关注了 TA、文集原生路由及账号资料（昵称/性别/生日/签名/头像），源接口已接入，Windows 与真实服务待验收。
- DLNA 投屏：原 TV 取流、局域网 SSDP 发现、设备切换和 AVTransport 播放；待实际 Windows/电视验证。
- 直播进房上报、令牌刷新与有限退避重连、普通弹幕/SC 举报；最小化停止直播 UI 定时器。
- 空降助手投稿、投票、类别修改、独立用户 ID、服务器状态/统计、颜色与显式启用的跳过统计。
- 独立热搜榜、用户视频/动态搜索及设置搜索；原版部分页面布局、视频搜索 gRPC、真实服务及 Windows 验收仍待完成。
- 直播弹幕 @TA 回复协议、用户名操作菜单、表情包选择与独立表情发送、屏蔽规则编辑和在线/日/周/月贡献榜（真实账号写入与 Windows 验证待完成）。
- 直播富文本聊天、点亮粉丝牌、回复与表情展示、SC 卡片/独立列表/到期清理、房间屏蔽规则、历史与实时消息 ID 去重（Windows 界面及真实接口尚待验证）。
- SponsorBlock 片段读取、按类别设置跳过策略、彩色进度条和手动跳过；番剧片头片尾仅在当前播放接口提供片段时可用（尚待 Windows/真实接口验证）。
- 全屏/画中画截图入口、原生视频帧 PNG 预览及确认保存（尚待 Windows 解码器验证）。
- 进度条鼠标悬停时间、横向拖动视频预览（原 videoshot 接口）、分段封面（新增，尚待 Windows 验证）。
- 基础弹幕、视频/动态/专栏 gRPC 评论读取与回复（支持表情、@ 用户、视频进度和转到动态，暂未实现完整富文本编辑）、UGC 点赞/投币/收藏/长按三连和添加稍后再看入口（此批移植尚未执行本地验证）。写入操作需要用户点击，自动验证只读取账户数据。
- Mica / Mica Alt / Acrylic / 纯色切换、材质调节、恢复系统默认、浅色/深色/系统主题。
- 黑色（浅色模式）和白色（深色模式）透明 P 字母图标；保留原图标的笔画与斜向开口，去掉外圈。
- 原生导航指示条、图标回弹、播放按钮反馈及封面连接动画。
- 触摸滑动调整进度和音量、双击播放暂停、长按 2 倍速。原项目全部手势尚待逐项迁移与真机测试。

## 备份兼容

设置 JSON 保留 `setting`、`video`、未知键和额外根字段；账户 JSON 保留以 UID 为键的 Cookie、`accessKey`、`refresh`、`buvid`、`type` 及未知字段。四种角色顺序为主账号、记录观看、推荐、视频取流。账户在本机使用当前用户 DPAPI 加密存储，未随安装包分发。

保留字段不表示该设置的行为已实现。支持的行为以当前页面和迁移清单为准。设置 JSON、账户 JSON 已适配；ZIP 综合归档已接入原版设置、账号、黑名单和搜索历史格式；评论与自定义字体暂不支持，导出前提示未加密凭据。

## 功耗与资源

列表使用虚拟化，图片限制解码尺寸，页面切换取消过期请求；弹幕使用数量受限的 Composition 动画，不使用逐帧 XAML 布局。播放界面更新只在可见且播放时启用，暂停/最小化/关闭时停止。关闭播放器释放媒体源和临时封面。材质拖动合并落盘。

系统媒体管线可以使用设备支持的硬件解码。实际解码方式、耗电和帧稳定性还需要不同设备、编码、清晰度及长时播放测试；目前没有证据宣称比 Flutter 版本更省电。

## 构建与打包

依赖 .NET 9 SDK、Windows SDK 及 WinUI 3 构建工具。

```powershell
./scripts/create-icons.ps1
./scripts/build.ps1 -Publish
./scripts/build-msix.ps1
dotnet run --project tests/PiliPiliNEXT.Checks -c Release
```

`build-msix.ps1` 使用 `packaging/signing.json` 绑定的当前用户证书，不导出私钥。MSIX 固定身份为 `PiliPiliNEXT`、发布者 `CN=muyan`，绑定证书有效期到 2043-11-17。后续更新保持身份与签名不变并递增清单版本。

本机数据目录为 `%LOCALAPPDATA%/PiliPiliNEXT`。`artifacts`、`verification`、参考源码和证书私钥不进入版本控制。

## 验证

关闭运行中的 PiliPiliNEXT，使用 PowerShell 7 在仓库根目录运行：

```powershell
./scripts/regression-smoke.ps1
./scripts/regression-smoke.ps1 -Ui
# Re-run only the main UI scenario using the existing published app:
./scripts/regression-smoke.ps1 -UiOnly -UiMode ui
# 可选：只读真实账户检查（备份放在仓库外）
./scripts/regression-smoke.ps1 -Ui -AccountBackup "C:\private\pilipili_account.json"
# 可选：同时生成已签名 MSIX（需要本机原证书私钥）
./scripts/regression-smoke.ps1 -Ui -Package
```

默认运行 Core 离线回归、图标与 Release 编译；-Ui 发布并顺序执行四种 UI 诊断。UI 诊断需要预先登录或导入账户，包含真实服务读取；结果位于 verification/regression-*/；summary.json 保留阶段结果，stage-details.json 另记应用报告状态、失败检查、进程退出码、超时和耗时。即使应用检查全部通过，进程退出失败仍标为失败。-UiOnly 复用上次发布的程序，不会编译新源码。每个 UI 报告旁的 .shutdown.json 记录关闭窗口阶段、隐藏耗时及清理异常；正常退出同样写入本机数据目录 shutdown-diagnostic.json。回归不会主动发布评论、投币、收藏或上传 WebDAV。真实触摸、解码、字幕显示、功耗和写入操作需另做人工检查。若发生视频页错误，可查看本机数据目录 playback-diagnostic.json 中的 stage、relatedState、relatedApiCode 等脱敏字段。

传入 `--account <JSON 路径>` 运行真实账户只读检查，报告只包含通过状态和错误类型，不包含 Cookie、令牌、UID、用户名或响应正文。

应用支持 `--verify-ui <报告路径>`，自动检查主题/材质、播放、暂停、定位和返回状态。运行前应先在应用内导入账户。此模式恢复原设置；报告不包含身份信息。

## 待迁移

完整路由和存储键见 [迁移清单](docs/migration-inventory.json)。直播、番剧、课程、下载与离线、私信、富文本回复、动态发布、完整用户空间、DLNA、WebDAV 的真实服务器兼容性及其他原有功能仍需完善。播放器目前使用系统媒体管线，尚无 MPV 后备方案，特殊编码依赖系统解码支持。

本项目使用 GPL-3.0，来源与组件说明见 [third-party/NOTICE.txt](third-party/NOTICE.txt)。

### 完整移植验收

`./scripts/regression-smoke.ps1 -Ui -RequireParity` 将执行现有编译与 UI 回归并检查迁移清单中所有路由的功能、交互及视觉验收记录。尚未完成的路由会明确报失败，不能用冒烟通过代替全功能复现。新增关注/订阅请求测试与原生按钮交互测试尚待 Windows 本机运行；所有真实账号写入仍需单独手工验证。验收方法与禁止误判的规则见 [完整验收规范](docs/parity-acceptance.md)。
