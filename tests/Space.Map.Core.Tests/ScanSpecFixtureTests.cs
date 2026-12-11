using System.Text.Json;
using FluentAssertions;
using Space.Map.Core.Scanning;
using Xunit;

namespace Space.Map.Core.Tests;

/// <summary>
/// Cross-language contract test. Consumes the same tests/fixtures/scan-spec.json
/// as the Rust rewrite (crates/space-map-core/tests/spec_fixture.rs). Keep both
/// copies byte-identical; set SPACE_MAP_FIXTURE to point both suites at one file.
/// </summary>
public sealed class ScanSpecFixtureTests : IDisposable
{
    private readonly string _testDirectory =
        Path.Combine(Path.GetTempPath(), "SpaceMap_Spec_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        GC.SuppressFinalize(this);

        try
        {
            if (Directory.Exists(_testDirectory))
            {
                Directory.Delete(_testDirectory, recursive: true);
            }
        }
        catch
        {
            // Temp cleanup is best effort.
        }
    }

    [Fact]
    public async Task SharedSpec_MatchesSingleThreadAndFanOut()
    {
        var spec = LoadSpec();
        spec.Version.Should().Be(1);
        Materialize(spec);

        foreach (var parallel in new[] { 1, 4 })
        {
            var scanner = new FileSystemDiskScanner();
            var result = await scanner.ScanAsync(
                new ScanOptions(_testDirectory) { MaxParallelism = parallel });

            result.Status.Should().Be(ScanResultStatus.Completed);
            result.Root.Should().NotBeNull();
            var root = result.Root!;

            root.SizeBytes.Should().Be(spec.Expected.RootSizeBytes);
            root.FileCount.Should().Be(spec.Expected.RootFileCount);
            root.DirectoryCount.Should().Be(spec.Expected.RootDirectoryCount);
            root.Children.Should().HaveCount(spec.Expected.RootChildCount);

            var sub = Child(root, "sub");
            sub.SizeBytes.Should().Be(spec.Expected.SubSizeBytes);
            sub.FileCount.Should().Be(spec.Expected.SubFileCount);

            var empty = Child(root, "empty");
            empty.SizeBytes.Should().Be(0);
            empty.Children.Should().BeEmpty();

            var many = Child(root, "many");
            many.SizeBytes.Should().Be(spec.Expected.ManySizeBytes);
            many.FileCount.Should().Be(spec.Expected.ManyFileCount);
            many.Children.Should().HaveCount(spec.Expected.ManyChildCount);

            var group = many.Children.Single(node => node.NodeType == ScanNodeType.VirtualGroup);
            group.AggregatedItemCount.Should().Be(spec.Expected.VirtualGroupAggregated);
            group.SizeBytes.Should().Be(spec.Expected.VirtualGroupSizeBytes);

            var top = result.TopFiles
                .Take(spec.Expected.TopFiles.Length)
                .Select(node => new ExpectedFile(node.Name, node.SizeBytes))
                .ToArray();
            top.Should().Equal(spec.Expected.TopFiles);
        }
    }

    private static Spec LoadSpec()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(FixturePath()));
        var root = document.RootElement;
        var generated = root.GetProperty("generated");
        var expected = root.GetProperty("expected");

        return new Spec(
            root.GetProperty("version").GetInt32(),
            root.GetProperty("files")
                .EnumerateArray()
                .Select(file => new SpecFile(
                    file.GetProperty("path").GetString()!,
                    file.GetProperty("size").GetInt64()))
                .ToArray(),
            root.GetProperty("directories")
                .EnumerateArray()
                .Select(directory => directory.GetString()!)
                .ToArray(),
            new Generated(
                generated.GetProperty("directory").GetString()!,
                generated.GetProperty("prefix").GetString()!,
                generated.GetProperty("count").GetInt32(),
                generated.GetProperty("first_size").GetInt64(),
                generated.GetProperty("size_step").GetInt64()),
            new Expected(
                expected.GetProperty("root_size_bytes").GetInt64(),
                expected.GetProperty("root_file_count").GetInt32(),
                expected.GetProperty("root_directory_count").GetInt32(),
                expected.GetProperty("root_child_count").GetInt32(),
                expected.GetProperty("sub_size_bytes").GetInt64(),
                expected.GetProperty("sub_file_count").GetInt32(),
                expected.GetProperty("many_size_bytes").GetInt64(),
                expected.GetProperty("many_file_count").GetInt32(),
                expected.GetProperty("many_child_count").GetInt32(),
                expected.GetProperty("virtual_group_aggregated").GetInt32(),
                expected.GetProperty("virtual_group_size_bytes").GetInt64(),
                expected.GetProperty("top_files")
                    .EnumerateArray()
                    .Select(file => new ExpectedFile(
                        file.GetProperty("name").GetString()!,
                        file.GetProperty("size").GetInt64()))
                    .ToArray()));
    }

    private void Materialize(Spec spec)
    {
        Directory.CreateDirectory(_testDirectory);

        foreach (var directory in spec.Directories)
        {
            Directory.CreateDirectory(Path.Combine(_testDirectory, directory));
        }

        foreach (var file in spec.Files)
        {
            var path = Path.Combine(_testDirectory, file.Path);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, new byte[(int)file.Size]);
        }

        var many = Path.Combine(_testDirectory, spec.Generated.Directory);
        Directory.CreateDirectory(many);

        for (var index = 0; index < spec.Generated.Count; index++)
        {
            var size = spec.Generated.FirstSize + spec.Generated.SizeStep * index;
            var name = $"{spec.Generated.Prefix}{index:D2}.bin";
            File.WriteAllBytes(Path.Combine(many, name), new byte[(int)size]);
        }
    }

    private static ScanNode Child(ScanNode node, string name) =>
        node.Children.Single(child => child.Name == name);

    private static string FixturePath()
    {
        var overridePath = Environment.GetEnvironmentVariable("SPACE_MAP_FIXTURE");
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            return overridePath;
        }

        return Path.Combine(AppContext.BaseDirectory, "fixtures", "scan-spec.json");
    }

    private sealed record Spec(
        int Version,
        SpecFile[] Files,
        string[] Directories,
        Generated Generated,
        Expected Expected);

    private sealed record SpecFile(string Path, long Size);

    private sealed record Generated(
        string Directory,
        string Prefix,
        int Count,
        long FirstSize,
        long SizeStep);

    private sealed record Expected(
        long RootSizeBytes,
        int RootFileCount,
        int RootDirectoryCount,
        int RootChildCount,
        long SubSizeBytes,
        int SubFileCount,
        long ManySizeBytes,
        int ManyFileCount,
        int ManyChildCount,
        int VirtualGroupAggregated,
        long VirtualGroupSizeBytes,
        ExpectedFile[] TopFiles);

    private sealed record ExpectedFile(string Name, long Size);
}
