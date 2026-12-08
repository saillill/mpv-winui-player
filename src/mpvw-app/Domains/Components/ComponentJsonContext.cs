using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace mpv_winui.Domains.Components;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(ComponentCatalog))]
[JsonSerializable(typeof(ComponentInstallation))]
[JsonSerializable(typeof(List<ComponentPreference>))]
public partial class ComponentJsonContext : JsonSerializerContext;
