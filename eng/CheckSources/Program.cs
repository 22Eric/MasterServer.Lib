using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

// Inspect the tested DLLs without loading them. Compare actual EmbeddedSource bytes,
// including BOM and line endings, against the checked-out library sources.
var embeddedSource = new Guid("0e8a571b-6926-466e-b4ad-8ab04611f5fe");
foreach (var file in args)
{
    var name = Path.GetFileNameWithoutExtension(file);
    var sources = Directory.EnumerateFiles(name, "*.cs", SearchOption.AllDirectories)
        .Select(path => Path.GetRelativePath(name, path).Replace('\\', '/'))
        .Where(path => !path.StartsWith("obj/") && !path.StartsWith("bin/"))
        .ToHashSet(StringComparer.Ordinal);
    using var stream = File.OpenRead(file);
    using var pe = new PEReader(stream);
    var entry = pe.ReadDebugDirectory().Single(e => e.Type == DebugDirectoryEntryType.EmbeddedPortablePdb);
    using var provider = pe.ReadEmbeddedPortablePdbDebugDirectoryData(entry);
    var pdb = provider.GetMetadataReader();
    foreach (var handle in pdb.CustomDebugInformation)
    {
        var info = pdb.GetCustomDebugInformation(handle);
        if (pdb.GetGuid(info.Kind) != embeddedSource) continue;
        var doc = pdb.GetDocument((DocumentHandle)info.Parent);
        var path = pdb.GetString(doc.Name).Replace('\\', '/');
        var relative = sources.SingleOrDefault(s => path.EndsWith("/" + name + "/" + s, StringComparison.Ordinal));
        if (relative == null)
        {
            // SDK-generated assembly metadata, not hand-written source.
            if (path.EndsWith("/" + name + ".AssemblyInfo.cs", StringComparison.Ordinal) ||
                path.EndsWith(".AssemblyAttributes.cs", StringComparison.Ordinal)) continue;
            throw new InvalidDataException($"Unexpected embedded file in {name}: {path}");
        }
        var blob = pdb.GetBlobReader(info.Value);
        int size = blob.ReadInt32();
        using var input = new MemoryStream(blob.ReadBytes(blob.RemainingBytes));
        using var data = new MemoryStream();
        if (size == 0) input.CopyTo(data);
        else
        {
            using var deflate = new DeflateStream(input, CompressionMode.Decompress);
            deflate.CopyTo(data);
            if (data.Length != size) throw new InvalidDataException(path);
        }
        if (!data.ToArray().SequenceEqual(File.ReadAllBytes(Path.Combine(name, relative))))
            throw new InvalidDataException($"Different embedded source: {path}");
        sources.Remove(relative);
    }
    if (sources.Count != 0)
        throw new InvalidDataException($"{name} missing embedded sources: {string.Join(", ", sources)}");
    Console.WriteLine($"{name}: embedded sources verified");
}
