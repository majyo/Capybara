using System.Runtime.CompilerServices;

namespace Capybara.Chat.Server.Services;

public sealed class FakeChatService(ILogger<FakeChatService> logger)
{
    public async IAsyncEnumerable<string> StreamReplyAsync(
        string sessionId,
        string prompt,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var normalizedPrompt = prompt.Trim();

        var answer = $"""
这是一个本地 fake assistant 响应。

session: {sessionId}

收到的用户输入:
{normalizedPrompt}

当前这条链路已经覆盖:
1. ASP.NET Core Server
2. WebSocket + JSON 协议
3. 流式 token 回传
4. TUI 客户端打印

下一步建议:
- 抽象 IChatModelClient 以替换真实 LLM
- 为会话增加持久化 store
- 把工具调用和事件总线拆出来
""";

        logger.LogInformation(
            "Streaming fake response for session {SessionId}.",
            sessionId);

        var index = 0;
        foreach (var chunk in Chunk(answer, 20))
        {
            await Task.Delay(
                TimeSpan.FromMilliseconds(90 + (index % 3) * 40),
                cancellationToken);

            yield return chunk;
            index++;
        }
    }

    private static IEnumerable<string> Chunk(string text, int chunkSize)
    {
        for (var i = 0; i < text.Length; i += chunkSize)
        {
            var length = Math.Min(chunkSize, text.Length - i);
            yield return text.Substring(i, length);
        }
    }
}
