using Kompanion.Client;
using Kompanion.Client.Accounts;
using Kompanion.Client.Forces;
using Kompanion.Client.Log;
using Kompanion.Client.Play;
using Kompanion.Core.Guide;
using Kompanion.Core.Reminders;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
builder.Services.AddAuthorizationCore(options => options.AddPolicy(AccountState.OwnerPolicy, policy => policy.RequireRole(AccountState.OwnerRole)));
builder.Services.AddScoped<AccountState>();
builder.Services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<AccountState>());
builder.Services.AddScoped<ArmyListStore>();
builder.Services.AddScoped<GameStore>();
builder.Services.AddScoped<ForceStore>();
builder.Services.AddScoped<LogStore>();
builder.Services.AddSingleton(_ => ReminderEngine.Load());
builder.Services.AddSingleton(sp => GuideBook.Load(sp.GetRequiredService<ReminderEngine>()));

await builder.Build().RunAsync();
