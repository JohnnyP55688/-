# XIVLauncherCN (Pink）

<img src="src/XIVLauncher/Resources/logo.png" alt="XIVLauncherCN (Pink）图标" width="96" />

这是面向《最终幻想 XIV》国服的 Windows 社区启动器预览版，基于 [XIVLauncherCN（Soil）3.0.1](https://github.com/AtmoOmen/FFXIVQuickLauncher/releases/tag/3.0.1)。感谢 AtmoOmen、XIVLauncher 与 Dalamud 贡献者。启动器依 GNU GPL v3 提供，详见 [LICENSE](LICENSE)。下列第三方插件各自独立维护。

## 安装与使用

1. 安装版运行 `PinkXIVLauncherCN-win-Setup.exe`。便携版解压整个 ZIP，打开 `PinkXIVLauncherCN.exe`。当前构建面向 Windows 11（x64），需要 .NET 10 Desktop Runtime。
2. 首次启动选择国服游戏根目录。当前预览版的 Dalamud 入口允许客户端 `2026.11.25.0000.0000`。客户端版本变化后需要重新验证适配。
3. 退出游戏，在登录页右下角打开「插件组件」，再点「安装首日组件」。安装使用独立目录 `%APPDATA%\PinkXIVLauncherCN`。如果原国服卫月已安装兼容版本，XIVLauncherCN (Pink）可从本机导入 WrathCombo、Questionable、vnavmesh、Lifestream、TextAdvance 的插件文件。它们的旧配置不会一同复制，缺失的组件会显示在登录页。
4. 登录后输入 `/pinkmap`，查看当前副本楼层、角色位置和已记录的路线。现有卫月目录里有对应 AutoDuty 路线时，可预览该路线。窗口也提供打开 WrathCombo 和 Questionable 的入口。
5. 登录页区分磁盘已安装与游戏内加载状态。游戏内加载状态来自地图组件写入的本地心跳。预览版仍需逐项完成战斗、任务执行及副本叠图的游戏内复测。

本版本提供原登录路径中的普通登录方式。WeGame 自动取登录凭据的辅助模块未打包。

## 服务与赞助

「服务与赞助」列出自愿赞助、按次配置迁移及故障排查，以及筹备中的配置备份和团队模板订阅。登录页左栏全部用于大幅广告，社区、工作室、合作三个广告位通过底部箭头切换。可按档期与维护者联系，明确展示内容、期限和报价。本地预览还没有收款、订阅激活、广告投放或点击统计服务。

在仓库主分支编辑 [PinkSponsors.json](src/XIVLauncher/PinkSponsors.json) 可更新广告位。每项包含 `Label` 和 `Title`，可选 `ImageURL`（JPG 或 PNG，最多 4 MB）、`Description`（副标题）与 `URL`（落地页链接）。图片铺满左栏并居中裁切，建议使用约 5:4 的画布，把重点放在中央。仅接受 HTTPS 跳转，点击后在系统浏览器打开。仓库尚未发布或离线时显示内置广告位，也可以在独立配置目录放同名文件覆盖。

## GitHub 更新

发行仓库预设为 `JohnnyP55688/-`。启动器直接读取 GitHub Releases 的公开下载文件。广告配置通过 GitHub Raw 分发。推送 `v*` 标签后，GitHub Actions 构建并发布安装包、便携包、Velopack 更新索引及更新包。使用安装版的用户可在启动时获取新版本。便携版可在 Releases 下载新版。无需自租更新服务器。游戏补丁沿用上游渠道。对于当前受支持的国服版本，如果本机已有能匹配校验清单的 OtterCorp Dalamud 15.0.4.2 构建和配套资源，Pink 会复制其核心和资源到自己的缓存目录。其他安装沿用原本的 Dalamud 分发渠道。兼容模式不读取旧启动器的账号或插件配置。

本地构建由 [Build-PinkPreview.ps1](scripts/Build-PinkPreview.ps1) 完成。需要 .NET 10 SDK、Rust、Velopack CLI 和 API 15 的 Dalamud 引用。构建与打包使用的第三方依赖见项目文件。兼容的现有 VCDIFF 原生库可通过 `-NativeShim` 显式指定。
