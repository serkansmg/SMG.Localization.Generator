using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

[Generator]
public class LocalizationGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // i18n klasöründeki .json dosyalarını topla
        var jsonFiles = context.AdditionalTextsProvider
            .Where(static file =>
                file.Path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) &&
                file.Path.Contains(Path.DirectorySeparatorChar + "i18n" + Path.DirectorySeparatorChar))
            .Collect();

        // Dosya içeriklerini oku ve process et
        var processed = jsonFiles.Select((files, ct) =>
        {
            var resources = new Dictionary<string, Dictionary<string, string>>(); // lang -> {key: value}
            var structures = new Dictionary<string, JsonElement>(); // scope -> root structure
            var languages = new HashSet<string>();

            // ⚡ Hash için global string builder
            var hashBuilder = new StringBuilder();

            foreach (var file in files)
            {
                var content = file.GetText(ct)?.ToString() ?? string.Empty;
                if (string.IsNullOrEmpty(content)) continue;

                // Dosya adından scope ve lang çıkar
                var fileName = Path.GetFileNameWithoutExtension(file.Path);
                var parts = fileName.Split('.');
                if (parts.Length < 2) continue;
                var scope = parts[0];
                var lang = parts[parts.Length - 1].ToLowerInvariant(); // ✅ ^1 yerine Length-1 kullandık

                languages.Add(lang);

                // JSON parse et ve dispose et
                using var doc = JsonDocument.Parse(content);

                // Structure'ı kaydet (ilk geleni al)
                if (!structures.ContainsKey(scope))
                {
                    structures[scope] = doc.RootElement.Clone();
                }

                // Flat key-value pairs çıkar
                var flatValues = new Dictionary<string, string>();
                FlattenJson(doc.RootElement, scope, "", flatValues);

                if (!resources.TryGetValue(lang, out var langDict))
                {
                    langDict = new Dictionary<string, string>();
                    resources[lang] = langDict;
                }

                foreach (var kv in flatValues)
                {
                    langDict[kv.Key] = kv.Value;
                }

                // ⚡ Hash için path + content ekle
                hashBuilder.Append(file.Path);
                hashBuilder.Append(content);
            }

            // ⚡ SHA256 hash üret
            string hash;
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                var bytes = Encoding.UTF8.GetBytes(hashBuilder.ToString());
                var hashed = sha.ComputeHash(bytes);
                hash = Convert.ToBase64String(hashed);
            }

            return new ProcessedData
            {
                Resources = resources.ToImmutableDictionary(),
                Structures = structures.ToImmutableDictionary(),
                Languages = languages.ToImmutableHashSet(),
                Hash = hash // ⚡ state değişimini zorlamak için
            };
        });

        // Kaynak kodu üret
        context.RegisterSourceOutput(processed, GenerateSource);
    }

    private static void FlattenJson(JsonElement element, string scope, string path, Dictionary<string, string> result)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                var newPath = string.IsNullOrEmpty(path) ? property.Name : $"{path}.{property.Name}";
                FlattenJson(property.Value, scope, newPath, result);
            }
        }
        else if (element.ValueKind == JsonValueKind.String)
        {
            var fullKey = $"{scope}.{path}";
            result[fullKey] = element.GetString() ?? "";
        }
    }

    private static void GenerateSource(SourceProductionContext context, ProcessedData data)
    {
        if (data.Structures.Count == 0) return;

        // Dependency Injection servisleri üret
        GenerateILocalizationService(context);
        GenerateLocalizationOptions(context);
        GenerateLocalizationService(context, data);
        GenerateServiceCollectionExtensions(context);
        GenerateLocalizationResources(context, data);

        // Static classes üret
        var sb = new StringBuilder();
        sb.AppendLine("namespace SMG.Localization.Generated");
        sb.AppendLine("{");

        // Abstract base class'ları üret
        foreach (var scope in data.Structures.Keys.OrderBy(s => s))
        {
            GenerateClass(sb, scope, data.Structures[scope], null, true, "", null);
        }

        // Abstract Localization
        sb.AppendLine("    public abstract class Localization");
        sb.AppendLine("    {");
        foreach (var scope in data.Structures.Keys.OrderBy(s => s))
        {
            var propName = ToPascalCase(scope);
            var propType = propName + "Scope";
            sb.AppendLine($"        public abstract {propType} {propName} {{ get; }}");
        }

        sb.AppendLine("    }");

        // Concrete class'ları üret (her lang için)
        var defaultLang = "en";
        foreach (var lang in data.Languages.OrderBy(l => l))
        {
            var langPrefix = ToPascalCase(lang) + "_";
            var langResources = data.Resources.TryGetValue(lang, out var langDict)
                ? langDict
                : new Dictionary<string, string>();
            var defaultResources = data.Resources.TryGetValue(defaultLang, out var defaultDict)
                ? defaultDict
                : new Dictionary<string, string>();
            // Lang-specific nested class'lar
            foreach (var scope in data.Structures.Keys.OrderBy(s => s))
            {
                var baseClassName = ToPascalCase(scope) + "Scope";
                GenerateClass(sb, scope, data.Structures[scope], langResources, defaultResources, false, langPrefix,
                    baseClassName, scope);
            }

            // Lang Localization
            var langClassName = ToPascalCase(lang) + "Localization";
            sb.AppendLine($"    public class {langClassName} : Localization");
            sb.AppendLine("    {");
            foreach (var scope in data.Structures.Keys.OrderBy(s => s))
            {
                var propName = ToPascalCase(scope);
                var propType = propName + "Scope";
                var concreteType = langPrefix + propName;
                sb.AppendLine($"        public override {propType} {propName} {{ get; }} = new {concreteType}();");
            }

            sb.AppendLine("    }");
        }

        // LocalizationManager (backward compatibility)
        sb.AppendLine("    public static class LocalizationManager");
        sb.AppendLine("    {");
        sb.AppendLine($"        private static Localization _current = new {ToPascalCase(defaultLang)}Localization();");
        sb.AppendLine();
        sb.AppendLine("        public static void SetLanguage(string lang)");
        sb.AppendLine("        {");
        sb.AppendLine("            switch (lang.ToLowerInvariant())");
        sb.AppendLine("            {");
        foreach (var lang in data.Languages)
        {
            var langClassName = $"{ToPascalCase(lang)}Localization";
            sb.AppendLine($"                case \"{lang}\": _current = new {langClassName}(); break;");
        }

        sb.AppendLine("            }");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        public static Localization Current => _current;");
        sb.AppendLine("    }");

        sb.AppendLine("}");

        context.AddSource("LocalizationManager.g.cs", SourceText.From(sb.ToString(), Encoding.UTF8));
    }

    private static void GenerateClass(StringBuilder sb, string localName, JsonElement structureElement,
        Dictionary<string, string> langResources, Dictionary<string, string> defaultResources,
        bool isAbstract, string prefix, string baseClassName, string currentScope)
    {
        var className = prefix + ToPascalCase(localName) + (isAbstract ? "Scope" : "");
        var inheritance = (!isAbstract && !string.IsNullOrEmpty(baseClassName)) ? $" : {baseClassName}" : "";

        sb.AppendLine($"    public {(isAbstract ? "abstract " : "")}class {className}{inheritance}");
        sb.AppendLine("    {");

        if (structureElement.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in structureElement.EnumerateObject())
            {
                var propName = ToPascalCase(property.Name);
                var nestedStructure = property.Value;

                if (nestedStructure.ValueKind == JsonValueKind.Object)
                {
                    // Nested class üret (recursive)
                    var nestedLocalName = localName + "_" + property.Name;
                    var nestedBase = ToPascalCase(nestedLocalName) + "Scope";
                    var nestedScope = currentScope + "." + property.Name;

                    if (isAbstract)
                    {
                        GenerateClass(sb, nestedLocalName, nestedStructure, null, null, true, "", null, null);
                        sb.AppendLine($"        public abstract {nestedBase} {propName} {{ get; }}");
                    }
                    else
                    {
                        GenerateClass(sb, nestedLocalName, nestedStructure, langResources, defaultResources, false,
                            prefix, nestedBase, nestedScope);
                        var concreteNested = prefix + ToPascalCase(nestedLocalName);
                        sb.AppendLine(
                            $"        public override {nestedBase} {propName} {{ get; }} = new {concreteNested}();");
                    }
                }
                else
                {
                    // Leaf string property
                    if (isAbstract)
                    {
                        sb.AppendLine($"        public abstract string {propName} {{ get; }}");
                    }
                    else
                    {
                        var fullKey = $"{currentScope}.{property.Name}";
                        string value = fullKey; // default
                        if (langResources != null && langResources.TryGetValue(fullKey, out var langValue))
                        {
                            value = langValue;
                        }
                        else if (defaultResources != null &&
                                 defaultResources.TryGetValue(fullKey, out var defaultValue))
                        {
                            value = defaultValue;
                        }

                        var escapedValue = EscapeString(value);
                        sb.AppendLine($"        public override string {propName} {{ get; }} = \"{escapedValue}\";");
                    }
                }
            }
        }

        sb.AppendLine("    }");
    }

    // Overload for abstract classes
    private static void GenerateClass(StringBuilder sb, string localName, JsonElement structureElement,
        object langResources, bool isAbstract, string prefix, string baseClassName)
    {
        GenerateClass(sb, localName, structureElement, null, null, isAbstract, prefix, baseClassName, localName);
    }

    private static void GenerateILocalizationService(SourceProductionContext context)
    {
        var code = @"#nullable disable
using System;

namespace SMG.Localization.Generated
{
    public interface ILocalizationService
    {
        string CurrentLanguage { get; }
        string DefaultLanguage { get; }
        string FallbackLanguage { get; }
        void SetLanguage(string language);
        string GetValue(string key);
        bool IsLanguageAvailable(string language);
        Localization Current { get; }
        
        // Event for language changes
        event EventHandler<LanguageChangedEventArgs> LanguageChanged;
    }
    
    public class LanguageChangedEventArgs : EventArgs
    {
        public string OldLanguage { get; }
        public string NewLanguage { get; }
        
        public LanguageChangedEventArgs(string oldLanguage, string newLanguage)
        {
            OldLanguage = oldLanguage;
            NewLanguage = newLanguage;
        }
    }
}";

        context.AddSource("ILocalizationService.g.cs", SourceText.From(code, Encoding.UTF8));
    }

    private static void GenerateLocalizationOptions(SourceProductionContext context)
    {
        var code = @"namespace SMG.Localization.Generated
{
    public class LocalizationOptions
    {
        public string DefaultLanguage { get; set; } = ""en"";
        public string FallbackLanguage { get; set; } = ""en"";
    }
}";

        context.AddSource("LocalizationOptions.g.cs", SourceText.From(code, Encoding.UTF8));
    }

    private static void GenerateLocalizationService(SourceProductionContext context, ProcessedData data)
    {
        var defaultLang = "en";
        var sb = new StringBuilder();

        sb.AppendLine("#nullable disable");
        sb.AppendLine("using Microsoft.Extensions.Options;");
        sb.AppendLine("using System;");
        sb.AppendLine();
        sb.AppendLine("namespace SMG.Localization.Generated");
        sb.AppendLine("{");
        sb.AppendLine("    public class LocalizationService : ILocalizationService");
        sb.AppendLine("    {");
        sb.AppendLine("        private readonly LocalizationOptions _options;");
        sb.AppendLine("        private readonly object _lock = new();");
        sb.AppendLine("        private string _currentLanguage;");
        sb.AppendLine("        private Localization _current;");
        sb.AppendLine();
        sb.AppendLine("        public event EventHandler<LanguageChangedEventArgs> LanguageChanged;");
        sb.AppendLine();
        sb.AppendLine("        public LocalizationService(IOptions<LocalizationOptions> options)");
        sb.AppendLine("        {");
        sb.AppendLine("            _options = options.Value;");
        sb.AppendLine("            _currentLanguage = _options.DefaultLanguage;");
        sb.AppendLine($"            _current = new {ToPascalCase(defaultLang)}Localization();");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        public string CurrentLanguage => _currentLanguage;");
        sb.AppendLine("        public string DefaultLanguage => _options.DefaultLanguage;");
        sb.AppendLine("        public string FallbackLanguage => _options.FallbackLanguage;");
        sb.AppendLine("        public Localization Current => _current;");
        sb.AppendLine();
        sb.AppendLine("        public void SetLanguage(string language)");
        sb.AppendLine("        {");
        sb.AppendLine("            if (string.IsNullOrWhiteSpace(language))");
        sb.AppendLine(
            "                throw new ArgumentException(\"Language cannot be null or empty\", nameof(language));");
        sb.AppendLine();
        sb.AppendLine("            string oldLanguage;");
        sb.AppendLine("            lock (_lock)");
        sb.AppendLine("            {");
        sb.AppendLine("                oldLanguage = _currentLanguage;");
        sb.AppendLine("                if (oldLanguage == language) return; // No change");
        sb.AppendLine();
        sb.AppendLine("                _currentLanguage = language;");
        sb.AppendLine("                switch (language.ToLowerInvariant())");
        sb.AppendLine("                {");
        foreach (var lang in data.Languages)
        {
            var langClassName = $"{ToPascalCase(lang)}Localization";
            sb.AppendLine($"                    case \"{lang}\": _current = new {langClassName}(); break;");
        }

        sb.AppendLine($"                    default: _current = new {ToPascalCase(defaultLang)}Localization(); break;");
        sb.AppendLine("                }");
        sb.AppendLine("            }");
        sb.AppendLine();
        sb.AppendLine("            // Fire event outside of lock");
        sb.AppendLine("            OnLanguageChanged(oldLanguage, language);");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        protected virtual void OnLanguageChanged(string oldLanguage, string newLanguage)");
        sb.AppendLine("        {");
        sb.AppendLine(
            "            LanguageChanged?.Invoke(this, new LanguageChangedEventArgs(oldLanguage, newLanguage));");
        sb.AppendLine("        }");
        sb.AppendLine();
        // ... GetValue ve diğer metodlar aynı kalacak
        sb.AppendLine("        public string GetValue(string key)");
        sb.AppendLine("        {");
        sb.AppendLine("            if (string.IsNullOrWhiteSpace(key))");
        sb.AppendLine("                return key;");
        sb.AppendLine();
        sb.AppendLine("            var value = GetValueForLanguage(key, _currentLanguage);");
        sb.AppendLine("            if (value != null)");
        sb.AppendLine("                return value;");
        sb.AppendLine();
        sb.AppendLine("            if (_currentLanguage != _options.FallbackLanguage)");
        sb.AppendLine("            {");
        sb.AppendLine("                value = GetValueForLanguage(key, _options.FallbackLanguage);");
        sb.AppendLine("                if (value != null)");
        sb.AppendLine("                    return value;");
        sb.AppendLine("            }");
        sb.AppendLine();
        sb.AppendLine("            return key;");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        public bool IsLanguageAvailable(string language)");
        sb.AppendLine("        {");
        sb.AppendLine("            if (string.IsNullOrWhiteSpace(language))");
        sb.AppendLine("                return false;");
        sb.AppendLine();
        sb.AppendLine("            return LocalizationResources.AvailableLanguages.Contains(language);");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        private string GetValueForLanguage(string key, string language)");
        sb.AppendLine("        {");
        sb.AppendLine("            try");
        sb.AppendLine("            {");
        sb.AppendLine("                return LocalizationResources.GetValue(key, language);");
        sb.AppendLine("            }");
        sb.AppendLine("            catch");
        sb.AppendLine("            {");
        sb.AppendLine("                return null;");
        sb.AppendLine("            }");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine("}");

        context.AddSource("LocalizationService.g.cs", SourceText.From(sb.ToString(), Encoding.UTF8));
    }

    private static void GenerateServiceCollectionExtensions(SourceProductionContext context)
    {
        var code = @"#nullable disable
using Microsoft.Extensions.DependencyInjection;
using System;

namespace SMG.Localization.Generated
{
    public static class ServiceCollectionExtensions
    {
        public static IServiceCollection AddLocalization(
            this IServiceCollection services, 
            Action<LocalizationOptions>? configure = null)
        {
            services.Configure<LocalizationOptions>(configure ?? (_ => { }));
            services.AddSingleton<ILocalizationService, LocalizationService>();
            
            return services;
        }
    }
}";

        context.AddSource("ServiceCollectionExtensions.g.cs", SourceText.From(code, Encoding.UTF8));
    }

    private static void GenerateLocalizationResources(SourceProductionContext context, ProcessedData data)
    {
        var languages = data.Languages.OrderBy(l => l).ToArray();
        var languagesArray = string.Join(", ", languages.Select(l => $"\"{l}\""));

        var sb = new StringBuilder();
        sb.AppendLine("#nullable disable");
        sb.AppendLine("using System.Collections.Generic;");
        sb.AppendLine();
        sb.AppendLine("namespace SMG.Localization.Generated");
        sb.AppendLine("{");
        sb.AppendLine("    internal static class LocalizationResources");
        sb.AppendLine("    {");
        sb.AppendLine(
            $"        internal static readonly HashSet<string> AvailableLanguages = new() {{ {languagesArray} }};");
        sb.AppendLine();
        sb.AppendLine(
            "        private static readonly Dictionary<string, Dictionary<string, string>> Resources = new()");
        sb.AppendLine("        {");

        foreach (var language in languages)
        {
            sb.AppendLine($"            [\"{language}\"] = new()");
            sb.AppendLine("            {");

            var resourcesForLang = data.Resources.GetValueOrDefault(language, new Dictionary<string, string>());
            foreach (var kv in resourcesForLang.OrderBy(x => x.Key))
            {
                var escapedValue = EscapeString(kv.Value);
                sb.AppendLine($"                [\"{kv.Key}\"] = \"{escapedValue}\",");
            }

            sb.AppendLine("            },");
        }

        sb.AppendLine("        };");
        sb.AppendLine();
        sb.AppendLine("        internal static string? GetValue(string key, string language)");
        sb.AppendLine("        {");
        sb.AppendLine("            if (Resources.TryGetValue(language, out var languageResources) &&");
        sb.AppendLine("                languageResources.TryGetValue(key, out var value))");
        sb.AppendLine("            {");
        sb.AppendLine("                return value;");
        sb.AppendLine("            }");
        sb.AppendLine("            return null;");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine("}");

        context.AddSource("LocalizationResources.g.cs", SourceText.From(sb.ToString(), Encoding.UTF8));
    }

    private static string EscapeString(string s) =>
        s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r");

    private static string ToPascalCase(string s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        return char.ToUpperInvariant(s[0]) + s.Substring(1);
    }

    // ProcessedData record'unu class'a çevir:
    private class ProcessedData
    {
        public ImmutableDictionary<string, Dictionary<string, string>> Resources { get; set; } =
            ImmutableDictionary<string, Dictionary<string, string>>.Empty;

        public ImmutableDictionary<string, JsonElement> Structures { get; set; } =
            ImmutableDictionary<string, JsonElement>.Empty;

        public ImmutableHashSet<string> Languages { get; set; } =
            ImmutableHashSet<string>.Empty;

        public string Hash { get; set; } = string.Empty;
    }
}