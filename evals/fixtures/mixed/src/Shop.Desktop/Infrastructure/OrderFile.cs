using System.IO;
using System.Text.Json;

namespace Shop.Desktop.Infrastructure;

internal sealed class OrderFile(string path) : IOrderFile
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public async Task<IReadOnlyList<OrderRecord>> LoadAsync(CancellationToken ct)
    {
        if (!File.Exists(path)) return [];
        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<List<OrderRecord>>(stream, Json, ct) ?? [];
    }

    public async Task SaveAsync(IReadOnlyList<OrderRecord> orders, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var stream = File.Create(path);
        await JsonSerializer.SerializeAsync(stream, orders, Json, ct);
    }
}
