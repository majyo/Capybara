using Capybara.Chat.Tui;

var endpoint = args.FirstOrDefault() ?? "ws://127.0.0.1:5050/ws/chat";
var client = new ChatConsoleClient(new Uri(endpoint));

await client.RunAsync();
