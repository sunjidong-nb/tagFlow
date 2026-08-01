using System.Runtime.InteropServices;
using TagFlow.Core.Interop;

namespace TagFlow.Core.Services;

/// <summary>文件身份标识：卷序列号 + 128 位文件引用号。</summary>
public readonly record struct FileIdentity(string VolumeSerial, string FileId)
{
    public bool IsValid => !string.IsNullOrEmpty(VolumeSerial) && !string.IsNullOrEmpty(FileId);

    public static readonly FileIdentity Empty = new(string.Empty, string.Empty);
}

/// <summary>
/// 基于 NTFS 文件引用号的身份服务。
/// 文件在同一卷内移动、重命名后引用号不变，因此可作为标签绑定的稳定主键；
/// 跨卷复制会产生新的引用号，此时由上层用「路径 + 名称」策略兜底。
/// 全程只以 FILE_READ_ATTRIBUTES 打开句柄，不读取、不修改文件内容与属性。
/// </summary>
public sealed class FileIdentityService
{
    /// <summary>卷序列号 -> 卷根目录（如 "C:\"）的缓存。</summary>
    private readonly Dictionary<string, string> _volumeRootCache = new(StringComparer.OrdinalIgnoreCase);

    private DateTime _volumeCacheStamp = DateTime.MinValue;

    /// <summary>读取指定文件/文件夹的身份标识。失败返回 <see cref="FileIdentity.Empty"/>。</summary>
    public FileIdentity TryGetIdentity(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return FileIdentity.Empty;
        }

        using var handle = OpenForQuery(path);
        if (handle == null || handle.IsInvalid)
        {
            return FileIdentity.Empty;
        }

        return ReadIdentity(handle);
    }

    /// <summary>批量读取身份标识。</summary>
    public IReadOnlyDictionary<string, FileIdentity> TryGetIdentities(IEnumerable<string> paths)
    {
        var result = new Dictionary<string, FileIdentity>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
        {
            if (!result.ContainsKey(path))
            {
                result[path] = TryGetIdentity(path);
            }
        }

        return result;
    }

    /// <summary>
    /// 依据身份标识反查当前真实路径。用于文件被移动/重命名后重新定位。
    /// 找不到（文件已彻底删除或跨卷）时返回 null。
    /// </summary>
    public string? TryResolvePath(FileIdentity identity)
    {
        if (!identity.IsValid)
        {
            return null;
        }

        var volumeRoot = ResolveVolumeRoot(identity.VolumeSerial);
        if (volumeRoot == null)
        {
            return null;
        }

        using var volumeHandle = OpenForQuery(volumeRoot);
        if (volumeHandle == null || volumeHandle.IsInvalid)
        {
            return null;
        }

        var bytes = HexToBytes(identity.FileId);
        if (bytes.Length != 16)
        {
            return null;
        }

        var descriptor = new NativeMethods.FILE_ID_DESCRIPTOR
        {
            dwSize = (uint)Marshal.SizeOf<NativeMethods.FILE_ID_DESCRIPTOR>(),
            Type = 2, // ExtendedFileIdType
            ExtendedFileId = new NativeMethods.FILE_ID_128 { Identifier = bytes }
        };

        using var fileHandle = NativeMethods.OpenFileById(
            volumeHandle,
            ref descriptor,
            NativeMethods.FILE_READ_ATTRIBUTES,
            NativeMethods.FILE_SHARE_READ | NativeMethods.FILE_SHARE_WRITE | NativeMethods.FILE_SHARE_DELETE,
            IntPtr.Zero,
            NativeMethods.FILE_FLAG_BACKUP_SEMANTICS);

        if (fileHandle.IsInvalid)
        {
            return null;
        }

        return GetFinalPath(fileHandle);
    }

    /// <summary>判断路径当前是否指向该身份标识所代表的对象。</summary>
    public bool Matches(string path, FileIdentity identity)
    {
        if (!identity.IsValid)
        {
            return false;
        }

        var current = TryGetIdentity(path);
        return current.IsValid
               && string.Equals(current.VolumeSerial, identity.VolumeSerial, StringComparison.OrdinalIgnoreCase)
               && string.Equals(current.FileId, identity.FileId, StringComparison.OrdinalIgnoreCase);
    }

    private static SafeFileHandleWrapper? OpenForQuery(string path)
    {
        try
        {
            var handle = NativeMethods.CreateFileW(
                ToExtendedPath(path),
                NativeMethods.FILE_READ_ATTRIBUTES,
                NativeMethods.FILE_SHARE_READ | NativeMethods.FILE_SHARE_WRITE | NativeMethods.FILE_SHARE_DELETE,
                IntPtr.Zero,
                NativeMethods.OPEN_EXISTING,
                // BACKUP_SEMANTICS 让文件夹也能被打开；OPEN_REPARSE_POINT 避免跟随快捷方式/联接点
                NativeMethods.FILE_FLAG_BACKUP_SEMANTICS | NativeMethods.FILE_FLAG_OPEN_REPARSE_POINT,
                IntPtr.Zero);

            return handle;
        }
        catch
        {
            return null;
        }
    }

    private static FileIdentity ReadIdentity(SafeFileHandleWrapper handle)
    {
        // 优先使用 FILE_ID_INFO，可拿到 128 位 ID，同时兼容 ReFS。
        var size = Marshal.SizeOf<NativeMethods.FILE_ID_INFO>();
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (NativeMethods.GetFileInformationByHandleEx(handle, NativeMethods.FileIdInfoClass, buffer, (uint)size))
            {
                var info = Marshal.PtrToStructure<NativeMethods.FILE_ID_INFO>(buffer);
                var idBytes = info.FileId.Identifier ?? new byte[16];
                if (idBytes.Any(b => b != 0))
                {
                    return new FileIdentity(
                        info.VolumeSerialNumber.ToString("X16"),
                        Convert.ToHexString(idBytes));
                }
            }
        }
        catch
        {
            // 落到下面的 64 位回退分支
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }

        // 回退：老系统或不支持 FileIdInfo 的卷，使用 64 位文件索引。
        if (NativeMethods.GetFileInformationByHandle(handle, out var legacy))
        {
            var index = ((ulong)legacy.nFileIndexHigh << 32) | legacy.nFileIndexLow;
            if (index != 0)
            {
                var idBytes = new byte[16];
                BitConverter.GetBytes(index).CopyTo(idBytes, 0);
                return new FileIdentity(
                    ((ulong)legacy.dwVolumeSerialNumber).ToString("X16"),
                    Convert.ToHexString(idBytes));
            }
        }

        return FileIdentity.Empty;
    }

    private static string? GetFinalPath(SafeFileHandleWrapper handle)
    {
        var buffer = new char[short.MaxValue];
        var length = NativeMethods.GetFinalPathNameByHandleW(
            handle,
            buffer,
            (uint)buffer.Length,
            NativeMethods.FILE_NAME_NORMALIZED | NativeMethods.VOLUME_NAME_DOS);

        if (length == 0 || length >= buffer.Length)
        {
            return null;
        }

        var raw = new string(buffer, 0, (int)length);
        return StripExtendedPrefix(raw);
    }

    private string? ResolveVolumeRoot(string volumeSerial)
    {
        if (DateTime.UtcNow - _volumeCacheStamp > TimeSpan.FromMinutes(2))
        {
            RefreshVolumeCache();
        }

        if (_volumeRootCache.TryGetValue(volumeSerial, out var cached))
        {
            return cached;
        }

        RefreshVolumeCache();
        return _volumeRootCache.TryGetValue(volumeSerial, out var refreshed) ? refreshed : null;
    }

    private void RefreshVolumeCache()
    {
        _volumeRootCache.Clear();
        _volumeCacheStamp = DateTime.UtcNow;

        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady)
                {
                    continue;
                }

                var root = drive.RootDirectory.FullName;
                using var handle = OpenForQuery(root);
                if (handle == null || handle.IsInvalid)
                {
                    continue;
                }

                var identity = ReadIdentity(handle);
                if (identity.IsValid)
                {
                    _volumeRootCache[identity.VolumeSerial] = root;
                }
            }
            catch
            {
                // 忽略不可用的驱动器
            }
        }
    }

    /// <summary>加上 \\?\ 前缀以支持超长路径。</summary>
    public static string ToExtendedPath(string path)
    {
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\??\", StringComparison.Ordinal))
        {
            return path;
        }

        if (path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return @"\\?\UNC\" + path.Substring(2);
        }

        return path.Length >= 2 && path[1] == ':' ? @"\\?\" + path : path;
    }

    public static string StripExtendedPrefix(string path)
    {
        if (path.StartsWith(@"\\?\UNC\", StringComparison.Ordinal))
        {
            return @"\\" + path.Substring(8);
        }

        return path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path.Substring(4) : path;
    }

    private static byte[] HexToBytes(string hex)
    {
        try
        {
            return Convert.FromHexString(hex);
        }
        catch
        {
            return Array.Empty<byte>();
        }
    }
}
