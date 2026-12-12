using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace Server.Qcat.LocalAdmin;

public sealed partial class ServerUpdateService
{
    private readonly object _backupGate = new();
    private string BackupRoot => Path.Combine(Path.GetDirectoryName(_manager.ConfigPath)!, "localadmin-backups");
    private const string BackupIndex = ".qcha-backup.json";
    private sealed record Backup(string Build, string[] Files);

    private void SaveRollback(LocalServerInstance instance, UpdateJob job, string rollback)
    {
        TryDeleteDirectory(instance, job, rollback[..^RollbackSuffix.Length] + FailedSuffix);
        try
        {
            lock (_backupGate)
            {
                Directory.SetLastWriteTimeUtc(rollback, DateTime.UtcNow);
                if (ReadBuildId(rollback, _options.SteamAppId) is not { } build) return;
                StoreBackup(rollback, $"{_options.SteamAppId}-{build}");
                RemoveUnusedBuilds();
            }
        }
        catch (Exception ex)
        {
            Log(instance, job, "warn", $"整理回滚备份失败：{ex.Message}");
        }
    }

    // 先写入公共文件和索引，再删除本服的重复文件。目录、链接及不同内容留在本服。
    private void StoreBackup(string rollback, string build)
    {
        string root = Path.Combine(BackupRoot, build);
        string data = Path.Combine(root, "files");
        Directory.CreateDirectory(data);
        var shared = new List<string>();
        var left = new byte[65536];
        var right = new byte[left.Length];
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
        foreach (var file in new DirectoryInfo(rollback).EnumerateFiles("*", options))
        {
            string relative = Path.GetRelativePath(rollback, file.FullName);
            if (relative.StartsWith("steamapps" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
            string target = Path.Combine(data, relative);
            if (File.Exists(target))
            {
                if (!FilesMatch(file, new FileInfo(target), left, right, CancellationToken.None)) continue;
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                string temp = Path.Combine(root, "copy.tmp");
                File.Copy(file.FullName, temp, true);
                File.Move(temp, target);
            }
            shared.Add(relative);
        }

        string index = Path.Combine(rollback, BackupIndex);
        File.WriteAllText(Path.Combine(root, $"{Guid.NewGuid():N}.ref"), index);
        File.WriteAllText(index + ".tmp", JsonSerializer.Serialize(new Backup(build, shared.ToArray())));
        File.Move(index + ".tmp", index);
        foreach (var relative in shared)
            File.Delete(Path.Combine(rollback, relative));
    }

    private void RestoreBackupFiles(string rollback, CancellationToken ct)
    {
        lock (_backupGate)
        {
            string index = Path.Combine(rollback, BackupIndex);
            if (!File.Exists(index)) return;
            var backup = JsonSerializer.Deserialize<Backup>(File.ReadAllText(index))!;
            string data = Path.Combine(BackupRoot, backup.Build, "files");
            foreach (string relative in backup.Files)
            {
                ct.ThrowIfCancellationRequested();
                File.Copy(Path.Combine(data, relative), Path.Combine(rollback, relative), true);
            }
            File.Delete(index);
        }
    }

    private void RemoveUnusedBuilds()
    {
        if (!Directory.Exists(BackupRoot)) return;
        foreach (string root in Directory.EnumerateDirectories(BackupRoot))
        {
            string build = Path.GetFileName(root);
            if (!Regex.IsMatch(build, @"^[0-9]+-[0-9]+$")) continue;
            var owners = new HashSet<string>(InstallPathComparer);
            foreach (string reference in Directory.EnumerateFiles(root, "*.ref"))
            {
                string index = File.ReadAllText(reference);
                if (!File.Exists(index) || JsonSerializer.Deserialize<Backup>(File.ReadAllText(index))?.Build != build || !owners.Add(index))
                    File.Delete(reference);
            }
            if (owners.Count == 0) Directory.Delete(root, true);
        }
    }

    internal void CleanupBackups(DateTime now)
    {
        DateTime cutoff = now.AddDays(-Math.Max(1, _options.UpdateBackupRetentionDays));
        foreach (var instance in _manager.Instances)
        {
            string live = ResolveInstallDirectory(instance.Definition, out var error);
            if (error is not null) continue;
            lock (_installGate)
            {
                if (instance.UpdateInProgress || SharedInstances(instance, live).Any(other => other.UpdateInProgress)) continue;
                foreach (string path in new[] { RollbackPathFor(live), live + FailedSuffix })
                {
                    try
                    {
                        if (Directory.Exists(path) && Directory.GetLastWriteTimeUtc(path) < cutoff &&
                            ReadBuildId(path, _options.SteamAppId) is not null)
                            Directory.Delete(path, true);
                    }
                    catch (Exception ex) { _log.LogWarning(ex, "清理过期更新备份失败：{Path}", path); }
                }
            }
        }
        lock (_backupGate) RemoveUnusedBuilds();
    }
}
