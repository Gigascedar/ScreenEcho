# ScreenEcho · 声随屏动

Windows 11 x64 多显示器应用音频自动跟随工具。为每块显示器绑定用户选择的扬声器、耳机或 DAC，按应用首个主窗口所在的屏幕自动切换整个应用的音频输出；**无需安装虚拟声卡**，基于系统自带 `.NET Framework 4.8`（C# / WPF）构建。

## 下载

当前正式版本：**1.0.3**。下载 [ScreenEcho-1.0.3-portable.zip](https://github.com/Gigascedar/ScreenEcho/releases/download/v1.0.3/ScreenEcho-1.0.3-portable.zip)，解压后运行 ScreenEcho.exe，无需安装。

## 核心特性

- **跨屏自动跟随**：通过进程外 `WinEvent` 钩子监听窗口位置与生命周期，按窗口与显示器的最大交集面积判定目标屏幕（默认 `120 ms` 防抖，支持界面调节 `40–500 ms`），不向游戏或应用注入代码。
- **首窗口锁定与接替**：绑定最早观察到的主窗口，新增弹窗或切换焦点不会抢占音频路由；首窗口关闭后由剩余最早观察到的窗口接替。
- **通话播放可选跟随**：可按应用独立开启“通话播放也跟随”，附加切换 Windows 通信输出角色（不切换麦克风）。
- **无损恢复与持久化**：自动路由不更改系统全局默认输出设备、音量、采样率或位深；关闭单条规则、移除规则或退出软件时尝试恢复应用原输出，异常中断遗留记录会在下次启动时自动处理恢复。
- **多风格界面与后台常驻**：侧栏下方四套无文字双色预设按钮（悬停显示名称）：勃艮第红与灰、薰衣草和天蓝、克莱因蓝和爱马仕橙、暖灰与香槟金；即时切换并记忆选择，不干扰音频路由，支持 75%–150% 缩放、关闭隐藏至系统托盘及开机自启动。

- **音频工作台**：按实际屏幕坐标展示拓扑，显示已请求目标与活动会话所在设备；按输出设备分组展示设备总音量与应用会话音量、静音和峰值。调节只作用于明确选中的设备或会话；自动路由本身不会更改音量。
- **应用路由模式**：跟随屏幕、固定输出、Windows 管理，支持临时接管（不写入永久规则），设备离线时保留当前输出、恢复原输出或选择备用设备。
- **暂停与恢复**：暂停保留当前输出；恢复原输出停止接管但保留规则；托盘可直接操作。
- **音频预设**：保存/应用屏幕绑定、应用规则、防抖与备用路由；预设不改变系统音量和设备默认音频格式。

- **设备试听**：在屏幕与设备页面点击试听，通过所选 WASAPI 输出设备直接播放约 1 秒的低电平提示音，可停止；不切换默认设备、不修改音量或静音。

- **临时聚焦：** 手动选择前景应用，其他活动会话按原音量比例降低，结束或正常退出时优先恢复未被手动调整的同一会话；恢复记录存于本地。
- **应用和设备音量上限：** 以 Windows 音量百分比设置，后台周期检查超限值；解除限制不提高当前音量，非硬件声压保护，不保证拦截瞬时外部调整。

## 从源码构建

仅依赖 Windows 自带 `.NET Framework 4.8` 编译器（`csc.exe`），无需额外安装第三方依赖或着色器编译器：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

默认输出目录为 `release-v1.0.3\`，包含 `ScreenEcho.exe`、`ScreenEcho.exe.config`、`THIRD-PARTY-NOTICES.txt` 与 `fonts\`。

## 测试与自检

- **只读自检**：
  ```powershell
  .\release-v1.0.3\ScreenEcho.exe --self-test "$PWD\self-test.json"
  ```
  验证跨屏最大交集、负坐标、四屏布局、120 ms 防抖与限速、首窗口策略、设备/显示器枚举及内部接口可用性。
- **静音进程路由测试**（依赖 `build.ps1` 同时编出的 `tests\DefaultProbe.exe`）：
  ```powershell
  .\release-v1.0.3\ScreenEcho.exe --routing-test "$PWD\routing-test.json"
  ```
- **双屏引擎集成测试**（会短暂拉起静音测试播放器窗口）：
  ```powershell
  powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\run-engine-tests.ps1
  ```
- **UI 冒烟测试**：
  ```powershell
  powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\run-ui-test.ps1
  ```
- **独立预览模式**：将主程序重命名为 `ScreenEcho.Preview.exe` 启动时，配置与日志读写隔离到同目录 `ScreenEcho.Preview-data\`，不会改动正式规则。

## 配置与已知边界

- **本地配置目录**：`%LOCALAPPDATA%\ScreenSound`（为兼容旧版 `ScreenSound` / `ScreenAural` 的规则与恢复记录而沿用），包含 `settings.json`、`recovery.json` 与本机 `activity.log`（均不上传）。
- **兼容边界**：
  - 按可执行文件完整路径分组处理，同路径多进程（如浏览器子进程）会联动处理。
  - 应用内部自行锁定物理输出设备、使用独占模式 / ASIO 或受保护进程可能不接受系统进程级输出策略接管。
  - 依赖未公开的 Windows `AudioPolicyConfig` 接口，系统版本更新后可能需要适配。

## 第三方声明与许可

- 字标字体 **Orbitron Variable** 遵循 SIL Open Font License 1.1，完整协议文本见 [assets/fonts/OFL-Orbitron.txt](assets/fonts/OFL-Orbitron.txt)。
- Windows 内部 `AudioPolicyConfig` 接口标识、虚表布局与端点字符串格式参考自 [EarTrumpet](https://github.com/File-New-Project/EarTrumpet)，本项目独立实现了原生 COM 适配器，完整上游声明与除外实体条款见 [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt)。
- 本仓库当前暂未附带独立的开源许可证文件（`LICENSE`）。
