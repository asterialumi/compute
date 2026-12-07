using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Compute;
using Compute.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

var url = builder.Configuration["Supabase:Url"]!;
var key = builder.Configuration["Supabase:Key"]!;

var supabase = new Supabase.Client(url, key, new Supabase.SupabaseOptions
{
    AutoConnectRealtime = false
});
await supabase.InitializeAsync();
builder.Services.AddSingleton(supabase);
builder.Services.AddScoped(_ => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
builder.Services.AddScoped<ChunkClaimService>();
builder.Services.AddScoped<VolunteerIdentityService>();
builder.Services.AddScoped<JobLifecycleService>();
builder.Services.AddScoped<ToastService>();
builder.Services.AddSingleton<DashboardStateService>();
builder.Services.AddTransient<VisibilityPoller>();
builder.Services.AddScoped<PresenceService>();

await builder.Build().RunAsync();