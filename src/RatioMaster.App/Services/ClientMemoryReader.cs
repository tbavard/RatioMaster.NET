using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using RatioMaster.Core.Clients;

namespace RatioMaster.Services;

public enum MemoryReadStatus
{
    Found,
    Unsupported,
    ProcessNotRunning,
    AccessDenied,
    NotFound,
}

public sealed record MemoryReadResult(MemoryReadStatus Status, ClientIdentityHint? Hint = null)
{
    public string Describe(string clientName) => Status switch
    {
        MemoryReadStatus.Found => $"Identity read from {clientName}.",
        MemoryReadStatus.Unsupported => $"{clientName} cannot be read from memory.",
        MemoryReadStatus.ProcessNotRunning => $"{clientName} is not running.",
        MemoryReadStatus.AccessDenied => $"Access to {clientName} was denied. Try running RatioMaster with the same rights as the client.",
        _ => $"No announce found in {clientName}. Make sure it is running and has at least one active torrent.",
    };
}

public interface IClientMemoryReader
{
    Task<MemoryReadResult> ReadAsync(ClientProfile profile, CancellationToken cancellationToken = default);
}

/// <summary>Finds the announce request of a running client in its memory and extracts its identity.</summary>
public sealed partial class ClientMemoryReader : IClientMemoryReader
{
    private const uint ProcessVmRead = 0x0010;
    private const uint ProcessQueryInformation = 0x0400;
    private const uint MemCommit = 0x1000;
    private const uint PageNoAccess = 0x01;
    private const uint PageGuard = 0x100;
    private const int ChunkSize = 1 << 20;
    private const int WindowBefore = 600;
    private const int WindowAfter = 2400;

    public Task<MemoryReadResult> ReadAsync(ClientProfile profile, CancellationToken cancellationToken = default)
    {
        if (!profile.Parse || string.IsNullOrEmpty(profile.ProcessName) || string.IsNullOrEmpty(profile.SearchString))
        {
            return Task.FromResult(new MemoryReadResult(MemoryReadStatus.Unsupported));
        }

        return Task.Run(() => Scan(profile, cancellationToken), cancellationToken);
    }

    private static MemoryReadResult Scan(ClientProfile profile, CancellationToken cancellationToken)
    {
        var processes = Process.GetProcessesByName(profile.ProcessName!);
        if (processes.Length == 0)
        {
            return new MemoryReadResult(MemoryReadStatus.ProcessNotRunning);
        }

        var pattern = Encoding.ASCII.GetBytes(profile.SearchString!);
        var denied = false;
        foreach (var process in processes)
        {
            using (process)
            {
                var handle = OpenProcess(ProcessVmRead | ProcessQueryInformation, false, (uint)process.Id);
                if (handle == IntPtr.Zero)
                {
                    denied = true;
                    continue;
                }

                try
                {
                    if (ScanProcess(handle, pattern, cancellationToken) is { } hint)
                    {
                        return new MemoryReadResult(MemoryReadStatus.Found, hint);
                    }
                }
                finally
                {
                    CloseHandle(handle);
                }
            }
        }

        return new MemoryReadResult(denied ? MemoryReadStatus.AccessDenied : MemoryReadStatus.NotFound);
    }

    private static ClientIdentityHint? ScanProcess(IntPtr handle, byte[] pattern, CancellationToken cancellationToken)
    {
        var buffer = new byte[ChunkSize + pattern.Length + WindowAfter];
        long address = 0;

        while (VirtualQueryEx(handle, checked((IntPtr)address), out var region, (UIntPtr)Marshal.SizeOf<MemoryBasicInformation>()) != UIntPtr.Zero)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var regionSize = (long)region.RegionSize;
            if (regionSize <= 0)
            {
                break;
            }

            if (region.State == MemCommit && (region.Protect & (PageNoAccess | PageGuard)) == 0)
            {
                var regionBase = (long)region.BaseAddress;
                for (long offset = 0; offset < regionSize; offset += ChunkSize)
                {
                    var length = (int)Math.Min(buffer.Length, regionSize - offset);
                    if (!ReadProcessMemory(handle, checked((IntPtr)(regionBase + offset)), buffer, (UIntPtr)length, out var read) || read == UIntPtr.Zero)
                    {
                        continue;
                    }

                    if (Search(buffer.AsSpan(0, (int)read), pattern) is { } hint)
                    {
                        return hint;
                    }
                }
            }

            address = (long)region.BaseAddress + regionSize;
        }

        return null;
    }

    private static ClientIdentityHint? Search(ReadOnlySpan<byte> memory, ReadOnlySpan<byte> pattern)
    {
        var position = 0;
        while (position < memory.Length)
        {
            var index = memory[position..].IndexOf(pattern);
            if (index < 0)
            {
                return null;
            }

            var match = position + index;
            var start = Math.Max(0, match - WindowBefore);
            var end = Math.Min(memory.Length, match + WindowAfter);
            var text = Encoding.Latin1.GetString(memory[start..end]);
            if (ClientMemoryScanner.Extract(text) is { PeerId: not null } hint)
            {
                return hint;
            }

            position = match + pattern.Length;
        }

        return null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryBasicInformation
    {
        public IntPtr BaseAddress;
        public IntPtr AllocationBase;
        public uint AllocationProtect;
        public ushort PartitionId;
        public UIntPtr RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr OpenProcess(uint desiredAccess, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint processId);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr handle);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial UIntPtr VirtualQueryEx(IntPtr process, IntPtr address, out MemoryBasicInformation buffer, UIntPtr length);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ReadProcessMemory(IntPtr process, IntPtr address, [Out] byte[] buffer, UIntPtr size, out UIntPtr bytesRead);
}
