namespace RolePlayer.API.Interop.Services;

using Dalamud.Game.Text.SeStringHandling.Payloads;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Client.UI.Shell;
using RolePlayer.API.Interop.Contracts;
using System;
using System.Buffers;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

public unsafe partial class NativeExecutionService : INativeExecutionService, IDisposable {
    private RaptureMacroModule.Macro* executionMacro = null;

    [GeneratedRegex(@"<at:(\d+):(\d+):([^>]+)>", RegexOptions.CultureInvariant)]
    private static partial Regex AutoTranslateTagRegex();

    public NativeExecutionService() { }

    private void EnsureMacroAllocated() {
        if (this.executionMacro != null) return;

        this.executionMacro = (RaptureMacroModule.Macro*)NativeMemory.AllocZeroed((nuint)sizeof(RaptureMacroModule.Macro));
        this.executionMacro->Name.Ctor();
        for (int i = 0; i < 15; i++) this.executionMacro->Lines[i].Ctor();
    }

    public void Execute(string commandOrMacroContent) {
        if (string.IsNullOrWhiteSpace(commandOrMacroContent)) return;

        var shellModule = RaptureShellModule.Instance();
        if (shellModule == null) return;

        this.EnsureMacroAllocated();

        var lines = commandOrMacroContent.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);

        this.executionMacro->Name.SetString(string.Empty);

        for (int i = 0; i < 15; i++) {
            if (i < lines.Length) {
                var parsedBytes = this.ParseMacroLine(lines[i]);
                fixed (byte* ptr = parsedBytes)
                    this.executionMacro->Lines[i].SetString(ptr);
            }
            else {
                this.executionMacro->Lines[i].SetString(string.Empty);
            }
        }

        shellModule->ExecuteMacro(this.executionMacro);
    }

    private byte[] ParseMacroLine(string line) {
        if (!line.Contains("<at:", StringComparison.Ordinal)) {
            int byteCount = Encoding.UTF8.GetByteCount(line);
            var buffer = new byte[byteCount + 1];
            Encoding.UTF8.GetBytes(line, 0, line.Length, buffer, 0);
            return buffer;
        }

        var matches = AutoTranslateTagRegex().Matches(line);

        using var ms = new MemoryStream();
        int lastIndex = 0;

        foreach (Match match in matches) {
            if (match.Index > lastIndex)
                WriteUtf8(ms, line.AsSpan(lastIndex, match.Index - lastIndex));

            if (uint.TryParse(match.Groups[1].ValueSpan, out uint group) && uint.TryParse(match.Groups[2].ValueSpan, out uint key)) {
                var payload = new AutoTranslatePayload(group, key);
                var payloadBytes = payload.Encode();
                ms.Write(payloadBytes, 0, payloadBytes.Length);
            }

            lastIndex = match.Index + match.Length;
        }

        if (lastIndex < line.Length)
            WriteUtf8(ms, line.AsSpan(lastIndex));

        ms.WriteByte(0);
        return ms.ToArray();
    }

    private static void WriteUtf8(Stream stream, ReadOnlySpan<char> chars) {
        if (chars.IsEmpty) return;

        int byteCount = Encoding.UTF8.GetByteCount(chars);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(byteCount);
        try {
            int written = Encoding.UTF8.GetBytes(chars, buffer);
            stream.Write(buffer, 0, written);
        }
        finally {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    public void Dispose() {
        if (this.executionMacro == null) return;

        this.executionMacro->Name.Dtor();
        for (int i = 0; i < 15; i++) this.executionMacro->Lines[i].Dtor();

        NativeMemory.Free(this.executionMacro);
        this.executionMacro = null;
    }
}