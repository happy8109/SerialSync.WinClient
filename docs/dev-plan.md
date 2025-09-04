## 项目开发计划（SerialSync.WinClient）

### 0. 开发原则
- 界面尽量简洁：仅保留串口连接、文本发送/接收、文件发送、进度与日志的必要控件。
- 严控功能范围：只做通过串口传输字符与单文件，不扩展网络/多会话/历史数据库等。
- 如非必须不引入依赖：优先使用 .NET Framework 自带能力（App.config/Settings、System.IO、System.IO.Ports）。允许采用稳定、社区主流且单一用途的基础依赖（例如 Newtonsoft.Json）。

### 1. 目标与范围
- **目标**: 开发基于 WinForms 的串口通信客户端，按 `winforms-client-dev-guide.md` 协议实现短消息与单文件可靠传输（含可选压缩、ACK/重试、进度统计）。
- **范围**:
  - 串口管理：打开/关闭、自动重连、参数配置（RTS/CTS 可选）。
  - 文本收发：短包协议、日志显示。
  - 文件收发：会话控制、分块传输、ACK/重传、进度与速率统计、保存文件。
  - UI：串口面板、文本区、文件传输区、进度与日志、接收确认弹窗。
  - 配置：使用 App.config/Settings（用户作用域）保存参数，提供简单导入/导出。
  - 日志：轻量文件日志（内置实现），不引入第三方库。

### 2. 架构与组件
- **SerialTransport**
  - 负责 `SerialPort` 打开/关闭/写入，后台线程读取，`OnBytesReceived(byte[])` 事件。
  - 支持自动重连（间隔/最大次数）。
- **ProtocolHandler**
  - 拆帧/组帧、状态机、会话管理（reqId→session）。
  - 事件：`OnTextReceived`、`OnFileRequest`、`OnFileProgress`、`OnFileReceived`、`OnError`。
- **FileTransferService**
  - 高层 API：`SendText(...)`、`SendFile(path, requireConfirm)`。
- **ConfigService**
  - 读写 `Properties.Settings`（用户作用域），启动时加载，关闭时保存；提供导入/导出 JSON 的简易功能（使用 Newtonsoft.Json）。
- **Logging**
  - 轻量文件日志：按天滚动（`logs/sync-YYYYMMDD.log`），`StreamWriter` 追加，提供最小级别过滤，不使用第三方依赖。
- **WinForms UI**
  - 主窗体分区：串口、文本、文件、进度、日志；确认弹窗。

### 3. 主要里程碑
1) M1 基础设施：配置系统（App.config/Settings）、轻量日志、.gitignore（已完成）。
2) M2 串口通讯：`SerialTransport` 与接收缓冲循环（拆帧框架）。
3) M3 短消息：短包编解码与 UI 展示/发送。
4) M4 文件控制：FILE_REQ/ACCEPT/REJECT，会话创建与确认弹窗。
5) M5 分块可靠传输：DATA/ACK/RETRY、重试机制、进度统计、保存文件。
6) M6 压缩：整体 Deflate 压缩/解压，参数开关。
7) M7 UI 完成度：设置面板（配置绑定）、错误提示与日志视图。
8) M8 互操作测试：覆盖测试清单与错误注入。

### 4. 任务拆解（开发清单）
- 配置与日志
  - 使用 Settings 保存串口与传输参数；启动加载、关闭保存
  - 轻量文件日志：最小级别过滤、按天滚动、异常捕获写入
- 串口与协议
  - `SerialTransport`：打开/关闭、读写、自动重连（间隔/最大次数）
  - 接收缓冲与拆帧：同步字节查找、三类帧优先级解析、校验和
  - 短消息：发送/接收、UI 事件
  - 文件控制：PACK/UNPACK、会话生命周期、确认弹窗/自动接受
  - 分块传输：切片、ACK 等待与超时、重试次数控制、幂等 ACK
  - 进度统计：百分比、速率、丢块、累计重试
  - 压缩：整文件 Deflate（可选）
- UI
  - 主界面：串口区域、文本区域、文件区域、进度条与日志
  - 设置面板：参数绑定（串口、传输、行为）与持久化（Settings）
  - 接收确认弹窗：文件名/大小、保存目录选择、超时策略
- 文档与测试
  - 使用说明与配置说明
  - 互操作测试：短消息/大文件/压缩开关/错误注入/性能目标

### 5. 配置方案（建议）
- 方式：优先使用 `Properties.Settings`（用户作用域）保存；提供“导入/导出配置”按钮（JSON）便于迁移。
- 关键项：
  - serial: `port, baudRate, dataBits, stopBits, parity, timeout, autoReconnect, reconnectInterval, maxReconnectAttempts, rtscts`
  - sync: `chunkSize, timeout, retryAttempts, compression, autoAccept, saveDir, confirmTimeout`
- 默认建议：`baudRate=115200`、`chunkSize=1024` 起步，可在 UI 中调整。

### 6. 测试计划（覆盖互操作清单）
- 短消息：中英文、二进制、连发稳定性
- 文件传输：小/中/大文件；`requireConfirm` 开/关
- 压缩：`compression` 开/关（双端一致）
- 超时与重试：模拟延迟/丢包，验证完成性与统计
- 错误注入：非法帧、校验失败、重复 DATA、未知 reqId
- 性能：速率 ≥ 50 KB/s，CPU < 30%，内存 < 100 MB（参考）
- 目录权限：不可写路径处理

### 7. 风险与对策
- 大 `chunkSize` 下的缓冲压力与时延：先以 1024 验证，再逐步增大
- 不同硬件的流控差异：提供 `rtscts` 开关并记录兼容性
- 串口抖动与断连：重连策略 + 指标日志（重连次数、耗时）
- UI 阻塞：串口与协议在后台线程，UI 用 `BeginInvoke` 更新

### 8. 依赖与版本
- .NET Framework 4.6.2+
- 串口：`System.IO.Ports`
- JSON：`Newtonsoft.Json`
- 日志：无第三方依赖


### 10. 运行时与语法限制（.NET Framework 4.6.2+）
- 目标运行时：.NET Framework 4.6.2 及以上（WinForms）。
- 语言版本：C# 7.x（7.0~7.3），禁止使用 C# 8+ 语法与特性（如 `^`/范围、可空引用类型、默认接口方法、async streams）。
- API 限制：
  - 不使用 `Span<T>/ReadOnlySpan<T>/Memory<T>`（避免额外引入 `System.Memory` 依赖）。
  - 并发采用 `Thread/Task`/`SynchronizationContext`，不使用 `System.Threading.Channels` 等较新 API。
  - 压缩使用 `System.IO.Compression.DeflateStream`。
- 库准入：允许 `Newtonsoft.Json`；其他库需评估价值与体量后再决定。
- 编译设置：保持经典 .csproj，必要时可将 `LangVersion` 指定为 `7.3`；不依赖 .NET Core/SDK 风格特性。

### 9. TODO 列表（功能任务分解）
- 基础设施
  - [ ] 添加 `Newtonsoft.Json` 引用并验证在 .NET 4.6.2 下可用
  - [ ] 轻量文件日志实现（按天滚动、最小级别过滤、异常写入）
  - [ ] `Properties.Settings` 增加串口与传输参数项（用户作用域）
  - [ ] `ConfigService`：启动加载 Settings、关闭保存；导入/导出 JSON（使用 Newtonsoft.Json）
  - [ ] 创建默认目录结构（`logs/`、默认 `saveDir`）与权限校验

- 串口层（SerialTransport）
  - [ ] 打开/关闭串口（端口名、波特率、数据位、停止位、奇偶校验、RTS/CTS）
  - [ ] 后台读取线程与缓冲聚合，`OnBytesReceived(byte[])` 事件
  - [ ] 写入发送 API（线程安全、异常处理）
  - [ ] 自动重连（间隔、最大次数、日志）
  - [ ] 连接状态与错误事件上报

- 协议层（ProtocolHandler）
  - [ ] 校验和工具与大端读写辅助
  - [ ] 短包打包/拆包与 `OnTextReceived`
  - [ ] 文件控制帧：FILE_REQ/ACCEPT/REJECT 的打包、解析与回调
  - [ ] 分块帧：DATA/ACK/RETRY 的打包/解析
  - [ ] 接收缓冲拆帧循环（三类帧优先级、长度判定、校验与分发）
  - [ ] 会话管理（reqId→session）、ACK 等待、超时与重试、幂等 ACK
  - [ ] 进度统计：percent、speed、lostBlocks、totalRetries

- 压缩
  - [ ] Deflate 整体压缩/解压实现（可开关）、与分块流程集成

- 服务层（FileTransferService）
  - [ ] `SendText(string/byte[])` 与事件落盘日志
  - [ ] `SendFile(path, requireConfirm)`：切片发送、ACK 同步、错误处理
  - [ ] 文件接收完成后的保存到 `saveDir`

- UI（WinForms）
  - [ ] 主界面布局：串口、文本、文件、进度、日志区
  - [ ] 串口控制：端口枚举、参数选择、连接/断开、状态展示
  - [ ] 文本：输入、发送、接收列表/区
  - [ ] 文件：选择文件、`requireConfirm` 开关、发送按钮
  - [ ] 进度：百分比、速率、丢块、重试显示
  - [ ] 日志视图（最近事件/错误）
  - [ ] 设置绑定：从 Settings 读取到控件、保存时回写 Settings
  - [ ] 接收确认弹窗：name/size 展示、保存目录选择、超时/自动接受策略

- 测试与验证
  - [ ] 短消息互通测试（中英文/二进制/连发）
  - [ ] 文件传输：小/中/大文件；`requireConfirm` 开/关
  - [ ] 压缩：compression 开/关（双方一致）
  - [ ] 超时重试：模拟延迟/丢包，确保可完成
  - [ ] 错误注入：非法帧、校验失败、重复 DATA、未知 reqId
  - [ ] 性能基线：≥ 50 KB/s、CPU < 30%、内存 < 100 MB
  - [ ] 目录权限与异常场景（不可写路径、断连/重连）

- 交付
  - [ ] 使用说明与配置说明（docs）
  - [ ] 发布配置（Release）、版本号与变更日志


