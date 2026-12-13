using System;
using System.IO;
using System.Text.Json;
using PurrNet;
using PurrNet.Packing;

int count = 0;
foreach (string file in Directory.GetFiles("Assets/Resources/GlassBridgeQuestions", "*.asset"))
    foreach (string line in File.ReadLines(file))
    {
        string trimmed = line.Trim();
        if (!trimmed.StartsWith("question: ") && !trimmed.StartsWith("correctAnswer: ") && !trimmed.StartsWith("wrongAnswer: ")) continue;
        string original = JsonSerializer.Deserialize<string>(trimmed.Substring(trimmed.IndexOf(':') + 1).Trim());
        using var packer = new BitPacker();
        StringUTF8Extensions.Write(packer, new StringUTF8(original));
        packer.ResetMode(true); packer.ResetPosition();
        StringUTF8 decoded = default;
        StringUTF8Extensions.Read(packer, ref decoded);
        if (decoded.value != original) throw new Exception("UTF8 mismatch: " + original);
        count++;
    }
using (var packer = new BitPacker())
{
    PackStrings.Write(packer, 'Đ'); PackStrings.Write(packer, 'đ');
    packer.ResetMode(true); packer.ResetPosition();
    char first=default, second=default;
    PackStrings.Read(packer, ref first); PackStrings.Read(packer, ref second);
    if (first != '\u0010' || second != '\u0011') throw new Exception("Unexpected legacy behavior");
}
Console.WriteLine($"PASS: actual PurrNet UTF8 serializer roundtripped {count} question/answer strings; legacy char serializer reproduced U+0010/U+0011.");
