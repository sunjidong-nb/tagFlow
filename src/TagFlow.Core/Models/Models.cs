namespace TagFlow.Core.Models;

/// <summary>被打标对象的存在状态。</summary>
public enum FileEntryState
{
    /// <summary>路径有效，文件存在。</summary>
    Normal = 0,

    /// <summary>路径失效且未能通过文件 ID 重新定位（可能在回收站或已被移动到未扫描位置）。</summary>
    Missing = 1,

    /// <summary>已确认位于回收站。</summary>
    Recycled = 2
}

/// <summary>标签分组，例如「项目分类」「优先级」。</summary>
public sealed class TagGroup
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
}

/// <summary>标签。支持分组归属与「主标签 &gt; 子标签」层级。</summary>
public sealed class Tag
{
    public long Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>十六进制颜色，例如 #4F8EF7。</summary>
    public string Color { get; set; } = TagColors.Palette[0];

    public string Remark { get; set; } = string.Empty;

    /// <summary>所属分组；单个标签仅归属一个分组。</summary>
    public long? GroupId { get; set; }

    /// <summary>父标签，用于层级子标签体系。</summary>
    public long? ParentId { get; set; }

    public bool IsFavorite { get; set; }

    /// <summary>累计使用次数，用于高频标签推荐。</summary>
    public long UseCount { get; set; }

    public string? LastUsedAt { get; set; }

    public int SortOrder { get; set; }

    public string CreatedAt { get; set; } = string.Empty;

    /// <summary>绑定的文件/文件夹数量（查询时填充，不落库）。</summary>
    public int BindingCount { get; set; }

    /// <summary>完整层级路径，如「项目A &gt; 设计稿 &gt; 紧急」（查询时填充）。</summary>
    public string FullPath { get; set; } = string.Empty;
}

/// <summary>被打标的文件或文件夹记录。</summary>
public sealed class FileEntry
{
    public long Id { get; set; }

    /// <summary>NTFS 卷序列号。</summary>
    public long VolumeSerial { get; set; }

    /// <summary>128位文件ID高64位。</summary>
    public long FileIdHigh { get; set; }

    /// <summary>128位文件ID低64位。</summary>
    public long FileIdLow { get; set; }

    /// <summary>最近一次已知的完整路径。</summary>
    public string Path { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>小写扩展名，含点号，如「.docx」。文件夹为空串。</summary>
    public string Extension { get; set; } = string.Empty;

    public bool IsDirectory { get; set; }

    public long Size { get; set; }

    public string? ModifiedAt { get; set; }

    public string CreatedAt { get; set; } = string.Empty;

    public string UpdatedAt { get; set; } = string.Empty;

    public FileEntryState State { get; set; }

    /// <summary>该对象绑定的标签（查询时填充）。</summary>
    public List<Tag> Tags { get; set; } = new();

    public bool HasIdentity => VolumeSerial != 0;
}

/// <summary>搜索历史记录。</summary>
public sealed class SearchHistoryItem
{
    public long Id { get; set; }

    /// <summary>序列化后的查询条件（JSON）。</summary>
    public string Payload { get; set; } = string.Empty;

    /// <summary>用于展示的条件摘要。</summary>
    public string Display { get; set; } = string.Empty;

    public string CreatedAt { get; set; } = string.Empty;
}

/// <summary>操作日志。</summary>
public sealed class OperationLogItem
{
    public long Id { get; set; }
    public string Category { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
    public bool Success { get; set; } = true;
    public string CreatedAt { get; set; } = string.Empty;
}

/// <summary>内置配色。</summary>
public static class TagColors
{
    /// <summary>10 种内置默认配色。</summary>
    public static readonly string[] Palette =
    {
        "#4F8EF7", // 蓝
        "#22C55E", // 绿
        "#F59E0B", // 琥珀
        "#EF4444", // 红
        "#A855F7", // 紫
        "#06B6D4", // 青
        "#EC4899", // 粉
        "#84CC16", // 柠檬
        "#F97316", // 橙
        "#64748B"  // 石板灰
    };

    private static int _cursor;

    /// <summary>按顺序轮询取一个默认色，避免新建标签颜色重复。</summary>
    public static string NextDefault()
    {
        var color = Palette[_cursor % Palette.Length];
        _cursor++;
        return color;
    }
}
