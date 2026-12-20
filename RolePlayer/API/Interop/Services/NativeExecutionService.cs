namespace RolePlayer.API.Interop.Services;

using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Client.UI.Shell;
using Microsoft.Extensions.DependencyInjection;
using RolePlayer.API.Interop.Contracts;
using RolePlayer.Core.Logging.Contracts;
using System;
using System.Buffers;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

public unsafe partial class NativeExecutionService : INativeExecutionService, IDisposable {
    private const int MacroLineCapacity = 15;
    private static readonly string[] LineSeparators = { "\r\n", "\r", "\n" };

    private IClientState? clientState;
    private IObjectTable? objectTable;
    private ICondition? condition;
    private IFramework? framework;
    private ILoggerService? logger;

    private readonly object executionLock = new();
    private RaptureMacroModule.Macro* executionMacro = null;
    private volatile bool isDisposed = false;

    [GeneratedRegex(@"<at:(\d+):(\d+):([^>]+)>", RegexOptions.CultureInvariant)]
    private static partial Regex AutoTranslateTagRegex();

    [ActivatorUtilitiesConstructor]
    public NativeExecutionService(
        IClientState clientState,
        IObjectTable objectTable,
        ICondition condition,
        IFramework framework,
        ILoggerService logger) {

        this.clientState = clientState;
        this.objectTable = objectTable;
        this.condition = condition;
        this.framework = framework;
        this.logger = logger;
    }

    public NativeExecutionService(
        IClientState clientState,
        IObjectTable objectTable,
        ICondition condition) {

        this.clientState = clientState;
        this.objectTable = objectTable;
        this.condition = condition;
    }

    public NativeExecutionService() { }

    private void EnsureMacroAllocated() {
        if (this.executionMacro != null) return;

        this.executionMacro = (RaptureMacroModule.Macro*)NativeMemory.AllocZeroed((nuint)sizeof(RaptureMacroModule.Macro));
        this.executionMacro->Name.Ctor();
        for (int i = 0; i < MacroLineCapacity; i++) this.executionMacro->Lines[i].Ctor();
    }

    public void Execute(string commandOrMacroContent) {
        if (string.IsNullOrWhiteSpace(commandOrMacroContent)) return;
        if (!this.CanExecuteSafely()) return;

        if (this.framework != null && !this.framework.IsInFrameworkUpdateThread) {
            _ = this.framework.RunOnFrameworkThread(() => this.ExecuteCore(commandOrMacroContent));
            return;
        }

        this.ExecuteCore(commandOrMacroContent);
    }

    private void ExecuteCore(string commandOrMacroContent) {
        lock (this.executionLock) {
            if (this.isDisposed || !this.CanExecuteSafely()) return;

            var shellModule = RaptureShellModule.Instance();
            if (shellModule == null) return;

            this.EnsureMacroAllocated();

            var lines = commandOrMacroContent.Split(LineSeparators, StringSplitOptions.None);
            if (lines.Length > MacroLineCapacity)
                this.logger?.Warning($"[NativeExecutionService] Macro content has {lines.Length} lines; truncating to {MacroLineCapacity} lines.");

            this.executionMacro->Name.SetString(string.Empty);

            for (int i = 0; i < MacroLineCapacity; i++) {
                if (i < lines.Length) this.SetMacroLineUtf8(i, lines[i]);
                else this.executionMacro->Lines[i].SetString(string.Empty);
            }

            shellModule->ExecuteMacro(this.executionMacro);
        }
    }

    private bool CanExecuteSafely() {
        if (this.isDisposed) return false;
        if (this.clientState != null && !this.clientState.IsLoggedIn) return false;
        if (this.objectTable != null && this.objectTable.LocalPlayer == null) return false;
        if (this.condition == null) return true;

        bool inTransition = this.condition[ConditionFlag.BetweenAreas] ||
                            this.condition[ConditionFlag.BetweenAreas51] ||
                            this.condition[ConditionFlag.LoggingOut];
        return !inTransition;
    }

    private void SetMacroLineUtf8(int lineIndex, string rawLine) {
        string line = rawLine.Contains('\0') ? rawLine.Replace("\0", string.Empty) : rawLine;

        if (!line.Contains("<at:", StringComparison.Ordinal)) {
            int maxByteCount = Encoding.UTF8.GetByteCount(line) + 1;
            byte[] rented = ArrayPool<byte>.Shared.Rent(maxByteCount);
            try {
                int written = Encoding.UTF8.GetBytes(line, 0, line.Length, rented, 0);
                rented[written] = 0;
                fixed (byte* ptr = rented)
                    this.executionMacro->Lines[lineIndex].SetString(ptr);
            }
            finally {
                ArrayPool<byte>.Shared.Return(rented);
            }
            return;
        }

        byte[] parsedBytes = ParseAutoTranslateLine(line);
        fixed (byte* ptr = parsedBytes)
            this.executionMacro->Lines[lineIndex].SetString(ptr);
    }

    private static byte[] ParseAutoTranslateLine(string line) {
        var matches = AutoTranslateTagRegex().Matches(line);

        using var ms = new MemoryStream();
        int lastIndex = 0;

        foreach (Match match in matches) {
            if (match.Index > lastIndex) WriteUtf8(ms, line.AsSpan(lastIndex, match.Index - lastIndex));

            if (uint.TryParse(match.Groups[1].ValueSpan, out uint group) && uint.TryParse(match.Groups[2].ValueSpan, out uint key)) {
                var payload = new AutoTranslatePayload(group, key);
                var payloadBytes = payload.Encode();
                ms.Write(payloadBytes, 0, payloadBytes.Length);
            }
            else {
                WriteUtf8(ms, match.ValueSpan);
            }

            lastIndex = match.Index + match.Length;
        }

        if (lastIndex < line.Length) WriteUtf8(ms, line.AsSpan(lastIndex));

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
        lock (this.executionLock) {
            if (this.isDisposed) return;
            this.isDisposed = true;

            if (this.executionMacro == null) return;

            this.executionMacro->Name.Dtor();
            for (int i = 0; i < MacroLineCapacity; i++) this.executionMacro->Lines[i].Dtor();

            NativeMemory.Free(this.executionMacro);
            this.executionMacro = null;
        }
    }
}