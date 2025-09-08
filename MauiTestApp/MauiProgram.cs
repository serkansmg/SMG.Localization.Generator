using Microsoft.Extensions.Logging;
using SMG.Localization.Generated;

namespace MauiTestApp;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts => { fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular"); });

        builder.Services.AddMauiBlazorWebView();

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif
        builder.Services.AddLocalization(options =>
        {
            options.DefaultLanguage = "en";
            options.FallbackLanguage = "en";
            
        });
        return builder.Build();
    }
}