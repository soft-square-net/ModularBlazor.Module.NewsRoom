// Serves the folder demo.ps1 published Elsa Studio into (DEMO_STUDIO_DIR). The gateway strips /studio/elsa before it
// forwards here. A path without a file is a page of the app, so it answers with index.html.
using Microsoft.Extensions.FileProviders;

var folder = Environment.GetEnvironmentVariable("DEMO_STUDIO_DIR") is { Length: > 0 } value
    ? value : throw new InvalidOperationException("DEMO_STUDIO_DIR is not set. Start the demo with demo.ps1.");
var app = WebApplication.CreateBuilder(args).Build();
var files = new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(folder), ServeUnknownFileTypes = true, DefaultContentType = "application/octet-stream"
};
app.UseStaticFiles(files);
app.MapFallbackToFile("index.html", files);
app.Run();
