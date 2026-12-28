using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace EndfieldIndustry.Services;

public sealed class AssemblyRefInfo
{
    public string Name { get; set; } = "";
    public Version Version { get; set; } = new(0, 0, 0, 0);
}

public sealed class AssemblyFacts
{
    public bool IsManaged { get; set; }
    public string AssemblyName { get; set; } = "";
    public Version AssemblyVersion { get; set; } = new(0, 0, 0, 0);
    public List<AssemblyRefInfo> References { get; set; } = new();
    public int LabApiPluginTypes { get; set; }
    public bool ReferencesLabApi => References.Any(r =>
        r.Name.Equals("LabApi", StringComparison.OrdinalIgnoreCase));
    public string Machine { get; set; } = "";
}

/// <summary>Reads only PE/.NET metadata. It never executes plugin code.</summary>
public static class AssemblyInspector
{
    public static AssemblyFacts Inspect(string path)
    {
        var facts = new AssemblyFacts();
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var pe = new PEReader(fs);
        facts.Machine = pe.PEHeaders.CoffHeader.Machine.ToString();
        if (!pe.HasMetadata) return facts;

        var md = pe.GetMetadataReader();
        facts.IsManaged = true;
        var def = md.GetAssemblyDefinition();
        facts.AssemblyName = md.GetString(def.Name);
        facts.AssemblyVersion = def.Version;

        foreach (var handle in md.AssemblyReferences)
        {
            var reference = md.GetAssemblyReference(handle);
            facts.References.Add(new AssemblyRefInfo
            {
                Name = md.GetString(reference.Name),
                Version = reference.Version
            });
        }

        foreach (var handle in md.TypeDefinitions)
        {
            var type = md.GetTypeDefinition(handle);
            if (type.BaseType.IsNil) continue;
            string? baseName = null;
            if (type.BaseType.Kind == HandleKind.TypeReference)
                baseName = md.GetString(md.GetTypeReference((TypeReferenceHandle)type.BaseType).Name);
            else if (type.BaseType.Kind == HandleKind.TypeDefinition)
                baseName = md.GetString(md.GetTypeDefinition((TypeDefinitionHandle)type.BaseType).Name);
            if (string.Equals(baseName, "Plugin", StringComparison.Ordinal))
                facts.LabApiPluginTypes++;
        }
        return facts;
    }

    public static bool ReferencesLabApiQuick(string path)
    {
        try { return Inspect(path).ReferencesLabApi; }
        catch { return false; }
    }
}
