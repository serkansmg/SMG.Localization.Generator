using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SMG.Localization.Generated;

// Host builder ile DI container setup
var host = Host.CreateDefaultBuilder(args)
    .ConfigureServices((context, services) =>
    {
        // Localization servisini register et
        services.AddLocalization(options =>
        {
            options.DefaultLanguage = "en";
            options.FallbackLanguage = "en";
           
        });
        
        // Diğer servisler
        services.AddSingleton<App>();
    })
    .ConfigureLogging(logging =>
    {
        logging.ClearProviders();
        logging.AddConsole();
        logging.SetMinimumLevel(LogLevel.Information);
    })
    .Build();

// App'i çalıştır
var app = host.Services.GetRequiredService<App>();
await app.RunAsync();

public class App
{
    private readonly ILocalizationService _localization;
    private readonly ILogger<App> _logger;

    public App(ILocalizationService localization, ILogger<App> logger)
    {
        _localization = localization;
        _logger = logger;
    }

    public async Task RunAsync()
    {
        Console.WriteLine("=== SMG Localization Demo ===");
        Console.WriteLine();

        // Service info
        Console.WriteLine($"Current Language: {_localization.CurrentLanguage}");
        Console.WriteLine($"Default Language: {_localization.DefaultLanguage}");
        Console.WriteLine($"Fallback Language: {_localization.FallbackLanguage}");
        Console.WriteLine();

        // Test English (default)
        Console.WriteLine("--- English (Default) ---");
        TestCurrentLanguage();
        Console.WriteLine();

        // Test Turkish
        if (_localization.IsLanguageAvailable("tr"))
        {
            Console.WriteLine("--- Switching to Turkish ---");
            _localization.SetLanguage("tr");
            TestCurrentLanguage();
            Console.WriteLine();
        }

        // Test language switching back
        Console.WriteLine("--- Switching back to English ---");
        _localization.SetLanguage("en");
        TestCurrentLanguage();
        Console.WriteLine();

        // Test static usage (backward compatibility)
        Console.WriteLine("--- Static Usage (Backward Compatibility) ---");
        LocalizationManager.SetLanguage("en");
        Console.WriteLine($"Static - App Name: {LocalizationManager.Current.Common.App.Name}");
        Console.WriteLine($"Static - Welcome Title: {LocalizationManager.Current.Home.Welcome.Title}");
        Console.WriteLine();

        // Test invalid language
        Console.WriteLine("--- Testing Invalid Language ---");
        _localization.SetLanguage("fr"); // French not available
        Console.WriteLine($"Set language to 'fr', current: {_localization.CurrentLanguage}");
        TestCurrentLanguage();
        Console.WriteLine();

        // Test direct GetValue method
        Console.WriteLine("--- Testing GetValue Method ---");
        Console.WriteLine($"Common.App.Name: {_localization.GetValue("Common.App.Name")}");
        Console.WriteLine($"Common.App.Version: {_localization.GetValue("Common.App.Version")}");
        Console.WriteLine($"NonExistent.Key: {_localization.GetValue("NonExistent.Key")}");
        Console.WriteLine();

        _logger.LogInformation("Localization demo completed successfully!");
    }

    private void TestCurrentLanguage()
    {
        Console.WriteLine($"Current Language: {_localization.CurrentLanguage}");
        
        // Test nested property access via DI service
        Console.WriteLine($"App Name: {_localization.Current.Common.App.Name}");
        Console.WriteLine($"App Version: {_localization.Current.Common.App.Version}");
        Console.WriteLine($"Save Button: {_localization.Current.Common.Buttons.Save}");
        Console.WriteLine($"Cancel Button: {_localization.Current.Common.Buttons.Cancel}");
        Console.WriteLine($"Welcome Title: {_localization.Current.Home.Welcome.Title}");
        Console.WriteLine($"Welcome Subtitle: {_localization.Current.Home.Welcome.Subtitle}");
        Console.WriteLine($"Header Title: {_localization.Current.Home.HeaderTitle}");
    }
}