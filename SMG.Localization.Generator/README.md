# SMG.Localization.Generator

A powerful source generator for strongly-typed localization in .NET applications with support for nested JSON structures, dependency injection, and real-time language switching.

[![NuGet](https://img.shields.io/nuget/v/SMGLocalization.SourceGenerator?style=flat-square)](https://www.nuget.org/packages/SMGLocalization.SourceGenerator/)
[![NuGet Downloads](https://img.shields.io/nuget/dt/SMGLocalization.SourceGenerator?style=flat-square)](https://www.nuget.org/packages/SMGLocalization.SourceGenerator/)

## Features

- **🎯 Strongly-typed localization** with full IntelliSense support
- **🏗️ Nested JSON structure** support (`Common.App.Name`, `Home.Welcome.Title`)
- **💉 Dependency Injection** integration with Microsoft.Extensions
- **🔄 Language change events** for real-time UI updates
- **⚡ Zero runtime overhead** - everything generated at compile time
- **🌐 Blazor and MAUI** support
- **🛡️ Fallback language** support for missing translations
- **📱 Cross-platform** compatible

## Installation

### From NuGet

```xml
<PackageReference Include="SMGLocalization.SourceGenerator" Version="1.0.0">
    <PrivateAssets>all</PrivateAssets>
    <IncludeAssets>runtime; build; native; contentfiles; analyzers</IncludeAssets>
</PackageReference>
```

### From Source

1. Clone this repository
2. Add project reference:

```xml
<ProjectReference Include="path\to\SMG.Localization.Generator\SMG.Localization.Generator.csproj"
                  OutputItemType="Analyzer"
                  ReferenceOutputAssembly="false" />
<AdditionalFiles Include="i18n\**\*.json" />
```

## Project Structure

This repository contains three projects:

- **SMG.Localization.Generator** - The source generator library
- **Demo.Consumer** - Console application example
- **MauiTestApp** - MAUI Blazor hybrid example

## Quick Start Guide

### 1. Create JSON localization files

Create an `i18n` folder in your project root and add JSON files using the pattern `{Scope}.{Language}.json`:

**i18n/Common.en.json:**
```json
{
  "App": {
    "Name": "Smart Lighting",
    "Version": "1.0"
  },
  "Buttons": {
    "Save": "Save",
    "Cancel": "Cancel"
  }
}
```

**i18n/Common.tr.json:**
```json
{
  "App": {
    "Name": "Akıllı Aydınlatma", 
    "Version": "1.0"
  },
  "Buttons": {
    "Save": "Kaydet",
    "Cancel": "İptal"
  }
}
```

**i18n/Home.en.json:**
```json
{
  "HeaderTitle": "Dashboard",
  "Welcome": {
    "Title": "Welcome!",
    "Subtitle": "Control your lights easily."
  }
}
```

### 2. Register services in your application

**Console Application:**
```csharp
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SMG.Localization.Generated;

var host = Host.CreateDefaultBuilder(args)
    .ConfigureServices(services =>
    {
        services.AddLocalization(options =>
        {
            options.DefaultLanguage = "en";
            options.FallbackLanguage = "en";
        });
    })
    .Build();
```

**MAUI Application (MauiProgram.cs):**
```csharp
using SMG.Localization.Generated;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
            });

        builder.Services.AddMauiBlazorWebView();
        
        builder.Services.AddLocalization(options =>
        {
            options.DefaultLanguage = "en";
            options.FallbackLanguage = "en";
        });

        return builder.Build();
    }
}
```

### 3. Use in your code

**Dependency Injection (Recommended):**
```csharp
@page "/"
@inject ILocalizationService Localization
@using SMG.Localization.Generated
@implements IDisposable

<h3>@Localization.Current.Common.App.Name</h3>
<p>@Localization.Current.Home.Welcome.Title</p>

<button @onclick="@(() => ChangeLanguage("en"))">English</button>
<button @onclick="@(() => ChangeLanguage("tr"))">Türkçe</button>

@code {
    protected override void OnInitialized()
    {
        Localization.LanguageChanged += OnLanguageChanged;
    }

    private void ChangeLanguage(string language)
    {
        Localization.SetLanguage(language);
    }

    private void OnLanguageChanged(object sender, LanguageChangedEventArgs e)
    {
        InvokeAsync(StateHasChanged); // Update UI
    }

    public void Dispose()
    {
        Localization.LanguageChanged -= OnLanguageChanged;
    }
}
```

**Static Usage (Alternative):**
```csharp
// Change language
LocalizationManager.SetLanguage("tr");

// Access localized strings
Console.WriteLine(LocalizationManager.Current.Common.App.Name);
Console.WriteLine(LocalizationManager.Current.Home.Welcome.Title);
```

## MAUI Specific Configuration

For MAUI projects, add this to your `.csproj` to prevent bundle errors:

```xml

<ItemGroup>
    <Content Remove="i18n\**\*.json" />
    <AdditionalFiles Include="i18n\**\*.json" CopyToOutputDirectory="Always"/>
</ItemGroup>
```

## Generated Code Examples

Based on your JSON files, the generator creates strongly-typed classes:

```csharp
// Generated from Common.en.json and Common.tr.json
public static class Common
{
    public static class App
    {
        public static string Name { get; } // "Smart Lighting" or "Akıllı Aydınlatma"
        public static string Version { get; } // "1.0"
    }
    
    public static class Buttons
    {
        public static string Save { get; } // "Save" or "Kaydet"
        public static string Cancel { get; } // "Cancel" or "İptal"
    }
}

// Generated from Home.en.json
public static class Home
{
    public static string HeaderTitle { get; } // "Dashboard"
    
    public static class Welcome
    {
        public static string Title { get; } // "Welcome!"
        public static string Subtitle { get; } // "Control your lights easily."
    }
}
```

## API Reference

### ILocalizationService

```csharp
public interface ILocalizationService
{
    string CurrentLanguage { get; }
    string DefaultLanguage { get; }
    string FallbackLanguage { get; }
    void SetLanguage(string language);
    string GetValue(string key);
    bool IsLanguageAvailable(string language);
    Localization Current { get; }
    event EventHandler<LanguageChangedEventArgs> LanguageChanged;
}
```

### LanguageChangedEventArgs

```csharp
public class LanguageChangedEventArgs : EventArgs
{
    public string OldLanguage { get; }
    public string NewLanguage { get; }
}
```

## Supported File Naming Patterns

- `Common.en.json` → Creates `Common` class for English
- `Home.tr.json` → Creates `Home` class for Turkish
- `Admin.fr.json` → Creates `Admin` class for French
- `Errors.de.json` → Creates `Errors` class for German

## Examples

Check out the example projects in this repository:

- **[Demo.Consumer](./Demo.Consumer/)** - Console application with full DI setup
- **[MauiTestApp](./MauiTestApp/)** - MAUI Blazor hybrid application

## Building from Source

```bash
# Clone the repository
git clone https://github.com/serkansmg/SMG.Localization.Generator.git
cd SMG.Localization.Generator

# Build the generator
dotnet build SMG.Localization.Generator

# Run console example
cd Demo.Consumer
dotnet run

# Run MAUI example (requires MAUI workload)
cd ../MauiTestApp
dotnet build
```
## Change Log
- force roslyn to re-generate code on every build to pick up new/removed json files

## Requirements

- .NET Standard 2.0 or higher
- Microsoft.Extensions.DependencyInjection
- Microsoft.Extensions.Options

## Contributing

Contributions are welcome! Please feel free to submit a Pull Request.

## License

This project is licensed under the MIT License.

## Support

If you encounter any issues or have questions, please [open an issue](https://github.com/serkansmg/SMG.Localization.Generator/issues) on GitHub.