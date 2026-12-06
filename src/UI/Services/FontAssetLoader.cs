using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;

namespace passX.Services;

internal static class FontAssetLoader
{
    private const string FallbackStack = "Consolas, Cascadia Mono, Courier New, monospace";

    public static void ApplyDotMatrixFontIfPresent(Application app)
    {
        try
        {
            var folderUri = new Uri("avares://passX/Assets/Fonts/");
            IEnumerable<Uri> assets = AssetLoader.GetAssets(folderUri, null);

            Uri? fontUri = assets.FirstOrDefault(u =>
                u.AbsolutePath.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) ||
                u.AbsolutePath.EndsWith(".otf", StringComparison.OrdinalIgnoreCase));

            if (fontUri is null)
            {
                return;
            }

            using Stream stream = AssetLoader.Open(fontUri);
            string? familyName = TryReadFontFamilyName(stream);
            if (!string.IsNullOrWhiteSpace(familyName))
            {
                app.Resources["DotMatrixFont"] = new FontFamily($"avares://passX/Assets/Fonts/#{familyName}, {FallbackStack}");
            }
        }
        catch
        {
        }
    }

    private static string? TryReadFontFamilyName(Stream stream)
    {
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        ReadOnlySpan<byte> data = ms.ToArray();

        if (data.Length < 12) return null;
        ushort numTables = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(4, 2));
        if (data.Length < 12 + numTables * 16) return null;

        int nameOffset = -1;
        int nameLength = 0;

        for (int i = 0; i < numTables; i++)
        {
            int entry = 12 + i * 16;
            if (data[entry] == (byte)'n' && data[entry + 1] == (byte)'a' &&
                data[entry + 2] == (byte)'m' && data[entry + 3] == (byte)'e')
            {
                nameOffset = (int)BinaryPrimitives.ReadUInt32BigEndian(data.Slice(entry + 8, 4));
                nameLength = (int)BinaryPrimitives.ReadUInt32BigEndian(data.Slice(entry + 12, 4));
                break;
            }
        }

        if (nameOffset < 0 || nameOffset + nameLength > data.Length || nameLength < 6)
        {
            return null;
        }

        ReadOnlySpan<byte> nameTable = data.Slice(nameOffset, nameLength);
        ushort count = BinaryPrimitives.ReadUInt16BigEndian(nameTable.Slice(2, 2));
        ushort stringOffset = BinaryPrimitives.ReadUInt16BigEndian(nameTable.Slice(4, 2));

        for (int i = 0; i < count; i++)
        {
            int record = 6 + i * 12;
            if (record + 12 > nameTable.Length) break;

            ushort platformId = BinaryPrimitives.ReadUInt16BigEndian(nameTable.Slice(record, 2));
            ushort nameId = BinaryPrimitives.ReadUInt16BigEndian(nameTable.Slice(record + 6, 2));
            ushort length = BinaryPrimitives.ReadUInt16BigEndian(nameTable.Slice(record + 8, 2));
            ushort offset = BinaryPrimitives.ReadUInt16BigEndian(nameTable.Slice(record + 10, 2));

            if (nameId != 1) continue;

            int start = stringOffset + offset;
            if (start + length > nameTable.Length) continue;

            ReadOnlySpan<byte> raw = nameTable.Slice(start, length);
            string decoded = platformId is 3 or 0
                ? Encoding.BigEndianUnicode.GetString(raw)
                : Encoding.ASCII.GetString(raw);

            if (!string.IsNullOrWhiteSpace(decoded))
            {
                return decoded.Trim('\0', ' ');
            }
        }

        return null;
    }
}
