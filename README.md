# Capybara.Chat

一个本地 agent chat 骨架，采用 `server + TUI client` 结构。

当前实现目标：

- `ASP.NET Core` 作为本地 server
- `System.Net.WebSockets` 作为轻量双向通信协议
- `JSON` 作为传输格式
- `TUI` 客户端用于本地联调
- `FakeChatService` 模拟流式回复，暂不接真实 LLM

## 项目结构

- `src/Capybara.Chat.Shared`
  协议常量、消息模型、 WebSocket JSON 编解码
- `src/Capybara.Chat.Server`
  本地聊天服务端，暴露 `/ws/chat`
- `src/Capybara.Chat.Tui`
  终端聊天客户端

## 协议设计

连接建立后，服务端先发送：

```json
{
  "type": "session.ready",
  "sessionId": "4a9f2d2cb6d54b59ab1f6cfca4f437ef",
  "content": "Session established.",
  "timestamp": "2026-04-13T08:00:00+00:00"
}
```

客户端发送用户消息：

```json
{
  "type": "chat.user",
  "sessionId": "4a9f2d2cb6d54b59ab1f6cfca4f437ef",
  "messageId": "d3c728f513834cb6ba5d3fdcf8cb4966",
  "role": "user",
  "content": "帮我总结这个架构"
}
```

服务端流式返回：

```json
{
  "type": "chat.assistant.delta",
  "sessionId": "4a9f2d2cb6d54b59ab1f6cfca4f437ef",
  "messageId": "9d6452384dfb43b89aa1b0e8842384b6",
  "replyTo": "d3c728f513834cb6ba5d3fdcf8cb4966",
  "role": "assistant",
  "content": "这是分段返回的内容",
  "sequence": 0
}
```

结束时返回：

```json
{
  "type": "chat.assistant.completed",
  "sessionId": "4a9f2d2cb6d54b59ab1f6cfca4f437ef",
  "messageId": "9d6452384dfb43b89aa1b0e8842384b6",
  "replyTo": "d3c728f513834cb6ba5d3fdcf8cb4966",
  "role": "assistant",
  "isFinal": true,
  "sequence": 8
}
```

## 运行

推荐直接使用仓库根目录脚本：

```powershell
.\dev.ps1 build
.\dev.ps1 run
.\dev.ps1 build_run
```

说明：

- `build`：构建整个 solution
- `run`：同时启动 server 和 TUI，要求当前配置已经 build 过
- `build_run`：先构建，再启动 server 和 TUI

可选参数：

```powershell
.\dev.ps1 build -Configuration Release
.\dev.ps1 run -Endpoint ws://127.0.0.1:5050/ws/chat
```

首次在当前工作区内恢复依赖：

```powershell
$env:APPDATA="$PWD\.appdata"
$env:DOTNET_CLI_HOME="$PWD\.dotnet"
$env:NUGET_PACKAGES="$PWD\.nuget\packages"
dotnet restore .\Capybara.Chat.sln /p:RestoreConfigFile="$PWD\NuGet.Config"
```

构建：

```powershell
$env:APPDATA="$PWD\.appdata"
$env:DOTNET_CLI_HOME="$PWD\.dotnet"
$env:NUGET_PACKAGES="$PWD\.nuget\packages"
dotnet build .\Capybara.Chat.sln /p:RestoreConfigFile="$PWD\NuGet.Config" -m:1 -nodereuse:false
```

启动服务端：

```powershell
$env:APPDATA="$PWD\.appdata"
$env:DOTNET_CLI_HOME="$PWD\.dotnet"
$env:NUGET_PACKAGES="$PWD\.nuget\packages"
dotnet run --no-restore --project .\src\Capybara.Chat.Server
```

启动 TUI：

```powershell
$env:APPDATA="$PWD\.appdata"
$env:DOTNET_CLI_HOME="$PWD\.dotnet"
$env:NUGET_PACKAGES="$PWD\.nuget\packages"
dotnet run --no-restore --project .\src\Capybara.Chat.Tui
```

默认连接地址：

- HTTP: `http://127.0.0.1:5050`
- WebSocket: `ws://127.0.0.1:5050/ws/chat`

## 后续建议

- 在 `Server` 中引入 `IChatModelClient`，把 fake service 替换为真实 LLM provider
- 给协议增加 tool call / tool result / interrupt 等事件
- 把会话状态从内存抽到 sqlite 或本地文件
- 为 GUI 适配层保留同一套 `Shared` 协议模型

## License

MIT. See [LICENSE](./LICENSE).
