using WaveFunctionCollapseWeb.Components;
using WaveFunctionCollapseWeb.Data;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddSingleton<TileImageRegistry>();
builder.Services.AddScoped<DataManager>(services =>
{
    var state = new DataManager();
    state.Start(services.GetRequiredService<IWebHostEnvironment>().WebRootPath);
    state.AttachImages(services.GetRequiredService<TileImageRegistry>());
    return state;
});
builder.Services.AddScoped(services => services.GetRequiredService<DataManager>().Generator);
builder.Services.AddScoped(services => services.GetRequiredService<DataManager>().Rules);
builder.Services.AddControllers();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseAntiforgery();
app.MapControllers();
app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
