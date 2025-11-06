using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Cartoon.Data;
using Cartoon.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorPages();
builder.Services.AddServerSideBlazor().AddHubOptions(options =>
{
    // Increase SignalR max message size to allow larger uploads (adjust as needed)
    options.MaximumReceiveMessageSize = 1024 * 1024 * 200; // 200 MB
});
builder.Services.AddSingleton<WeatherForecastService>();

// Register video processing service
builder.Services.AddSingleton<VideoProcessingService>();

var app = builder.Build();

// Ensure temp directory exists at startup
var wwwroot = app.Environment.WebRootPath ?? Path.Combine(AppContext.BaseDirectory, "wwwroot");
Directory.CreateDirectory(Path.Combine(wwwroot, "temp"));

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseStaticFiles();

app.UseRouting();

app.MapBlazorHub();
app.MapFallbackToPage("/_Host");

app.Run();