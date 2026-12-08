using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace mpv_winui.Domains.Components;

public sealed class ComponentCatalog
{
    public int SchemaVersion { get; set; } = 1;
    public string Revision { get; set; } = "";
    public List<ComponentDefinition> Components { get; set; } = [];
}

public sealed class ComponentDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Version { get; set; } = "";
    public string Adapter { get; set; } = "";
    public string OfficialUrl { get; set; } = "";
    public string License { get; set; } = "";
    public string Compatibility { get; set; } = "";
    public List<string> Platforms { get; set; } = [];
    public List<string> Dependencies { get; set; } = [];
    public List<ComponentPayload> Payloads { get; set; } = [];
}

public sealed class ComponentPayload
{
    public string FileName { get; set; } = "";
    public string Url { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public string Archive { get; set; } = "file";
    public long Size { get; set; }
    public List<string> Mirrors { get; set; } = [];
    public List<string> RequiredFiles { get; set; } = [];
}

public sealed class ComponentPreference
{
    public string Id { get; set; } = "";
    public bool Enabled { get; set; }
    public int Order { get; set; }
    public string Preset { get; set; } = "";
    public Dictionary<string, double> Parameters { get; set; } = [];
    public string MirrorUrl { get; set; } = "";
}

public sealed class ComponentInstallation
{
    public ComponentDefinition Definition { get; set; } = new();
    public List<ComponentInstalledFile> Files { get; set; } = [];
    [JsonIgnore]
    public string VersionPath { get; set; } = "";
}

public sealed class ComponentInstalledFile
{
    public string RelativePath { get; set; } = "";
    public long Length { get; set; }
    public string Sha256 { get; set; } = "";
}

public enum ComponentInstallStatus { NotInstalled, Installed, Damaged }
public sealed record ComponentInspection(ComponentInstallStatus Status, ComponentInstallation? Installation, string Message);
public sealed record ComponentProgress(string ComponentId, string Stage, long ReceivedBytes, long TotalBytes);
