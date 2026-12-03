using WaveFunctionCollapseWeb.Components;
using WaveFunctionCollapseWeb.Data;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddSingleton<TileImageRegistry>();
builder.Services.AddScoped<DataManager>(services =>
{
    var state = new DataManager();
    state.AttachImages(services.GetRequiredService<TileImageRegistry>());
    state.Start(services.GetRequiredService<IWebHostEnvironment>().WebRootPath);
    return state;
});
builder.Services.AddScoped(services => services.GetRequiredService<DataManager>().Generator);
builder.Services.AddScoped(services => services.GetRequiredService<DataManager>().Rules);
builder.Services.AddControllers();

var app = builder.Build();


// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();


app.UseAntiforgery();
app.MapControllers();
app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
