using Android.App;
using Android.Content;
using Android.Provider;
using AUri = Android.Net.Uri;

namespace SyncMobile.Storage;

/// <summary>Hộp thoại chọn folder của Android. Mỗi lần chỉ chọn được một folder.</summary>
public static class FolderPicker
{
    private const int RequestCode = 7301;
    private static TaskCompletionSource<AUri?>? _pending;

    public static Task<AUri?> PickAsync()
    {
        _pending?.TrySetResult(null);
        _pending = new TaskCompletionSource<AUri?>();
        var intent = new Intent(Intent.ActionOpenDocumentTree);
        intent.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission
                        | ActivityFlags.GrantPersistableUriPermission | ActivityFlags.GrantPrefixUriPermission);
        Platform.CurrentActivity!.StartActivityForResult(intent, RequestCode);
        return _pending.Task;
    }

    internal static void OnResult(int requestCode, Result result, Intent? data)
    {
        if (requestCode != RequestCode) return;
        var uri = result == Result.Ok ? data?.Data : null;
        // Giữ quyền qua các lần khởi động lại máy.
        if (uri is not null)
            Android.App.Application.Context.ContentResolver!.TakePersistableUriPermission(uri,
                ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission);
        _pending?.TrySetResult(uri);
        _pending = null;
    }

    /// <summary>Tạo folder con "&lt;tên&gt;" trong folder vừa chọn, trùng thì thêm _(1), _(2)…</summary>
    public static AUri CreateChild(AUri tree, string name)
    {
        var resolver = Android.App.Application.Context.ContentResolver!;
        var rootId = SafFileSystem.RootIdOf(tree);
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var c = resolver.Query(DocumentsContract.BuildChildDocumentsUriUsingTree(tree, rootId)!,
                   [DocumentsContract.Document.ColumnDisplayName], null, null, null))
            while (c?.MoveToNext() == true) existing.Add(c.GetString(0)!);

        var unique = name;
        for (int n = 1; existing.Contains(unique); n++) unique = $"{name}_({n})";
        return DocumentsContract.CreateDocument(resolver, DocumentsContract.BuildDocumentUriUsingTree(tree, rootId)!,
                   DocumentsContract.Document.MimeTypeDir, unique)
               ?? throw new IOException("Không tạo được folder ở đây.");
    }

    /// <summary>"primary:DCIM/Camera" → "DCIM/Camera".</summary>
    public static string Describe(string folderUri)
    {
        var id = SafFileSystem.RootIdOf(AUri.Parse(folderUri)!);
        var i = id.IndexOf(':');
        var path = i >= 0 ? id[(i + 1)..] : id;
        return path.Length == 0 ? "Thẻ nhớ" : path;
    }

    /// <summary>Trả lại quyền của folder không dùng nữa.</summary>
    public static void Release(string oldUri, string newUri)
    {
        var resolver = Android.App.Application.Context.ContentResolver!;
        static string? Tree(string u) => DocumentsContract.GetTreeDocumentId(AUri.Parse(u)!);
        if (Tree(oldUri) == Tree(newUri)) return;
        foreach (var p in resolver.PersistedUriPermissions)
            if (DocumentsContract.GetTreeDocumentId(p.Uri!) == Tree(oldUri))
                resolver.ReleasePersistableUriPermission(p.Uri!, ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission);
    }
}
