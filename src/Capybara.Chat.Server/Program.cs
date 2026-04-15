using Capybara.Chat.Server.Services;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.UseUrls(
    builder.Configuration["Server:Url"] ?? "http://127.0.0.1:5050");

builder.Services.AddSingleton<FakeChatService>();
builder.Services.AddTransient<ChatWebSocketSession>();

var app = builder.Build();

app.UseWebSockets(new WebSocketOptions
{
    KeepAliveInterval = TimeSpan.FromSeconds(20)
});

app.MapGet("/", () => Results.Ok(new
{
    name = "Capybara.Chat.Server",
    protocol = "websocket+json",
    endpoint = "/ws/chat"
}));

app.MapGet("/health", () => Results.Ok(new
{
    status = "ok",
    utc = DateTimeOffset.UtcNow
}));

app.Map("/ws/chat", async context =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new
        {
            error = "WebSocket request required."
        });
        return;
    }

    using var socket = await context.WebSockets.AcceptWebSocketAsync();
    var session = context.RequestServices.GetRequiredService<ChatWebSocketSession>();
    await session.RunAsync(socket, context.RequestAborted);
});

app.Run();
