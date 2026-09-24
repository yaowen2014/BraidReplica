using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// macOS 构建成功后自动在 <c>.app</c> 旁边生成同名 <c>.tar.gz</c>。
///
/// 动机：在 Windows 编辑器上打出的 macOS 包，用普通 zip 传给 Mac 后主程序会失去可执行位
/// （Windows 的压缩工具不写 Unix 权限位），表现为双击时「应用程序无法打开」。这里改用 WSL 的
/// GNU tar 并显式指定 <c>--mode=755</c>，归档里每个文件都带可执行位；Mac 上只要用
/// <c>tar xzf</c> 解压（不要用 Finder 双击解压）即可直接运行。
/// </summary>
public sealed class MacBuildArchiver : IPostprocessBuildWithReport
{
    /// <summary>Runs after the platform's own post-process steps.</summary>
    public int callbackOrder => 1000;

    public void OnPostprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.StandaloneOSX)
        {
            return;
        }

        // BuildSummary has no product name field; the player name is the editor's product name.
        var appPath = ResolveAppBundle(report.summary.outputPath, Application.productName);
        if (appPath == null)
        {
            Debug.LogWarning(
                $"[MacBuildArchiver] 没在 '{report.summary.outputPath}' 找到 .app，跳过 tar.gz 打包。");
            return;
        }

        // report.summary.result is still Unknown inside the postprocess callback, so the bundle itself
        // is the reliable success signal: Info.plist plus a launchable executable.
        var executable = Path.Combine(appPath, "Contents", "MacOS", Application.productName);
        if (!File.Exists(Path.Combine(appPath, "Contents", "Info.plist")) || !File.Exists(executable))
        {
            Debug.LogWarning($"[MacBuildArchiver] '{appPath}' 不完整（缺 Info.plist 或可执行文件），跳过打包。");
            return;
        }

        var parent = Path.GetDirectoryName(appPath);
        var appName = Path.GetFileName(appPath);
        var archive = Path.Combine(parent, Path.GetFileNameWithoutExtension(appName) + ".tar.gz");
        if (File.Exists(archive))
        {
            File.Delete(archive);
        }

        // --mode=755 是关键：不依赖文件系统上报的权限位，归档里每个文件都是 755。
        var arguments = $"-e tar czf \"{ToWslPath(archive)}\" --mode=755 -C \"{ToWslPath(parent)}\" \"{appName}\"";
        if (RunProcess("wsl.exe", arguments, out var error))
        {
            var sizeMb = new FileInfo(archive).Length / (1024 * 1024);
            Debug.Log($"[MacBuildArchiver] 已生成 {archive}（{sizeMb} MB，权限位 755）");
            return;
        }

        Debug.LogWarning(
            $"[MacBuildArchiver] WSL tar 打包失败：{error}\n" +
            "可手动打包（Windows PowerShell）：\n" +
            $"wsl -e tar czf \"{archive}\" --mode=755 -C \"{parent}\" \"{appName}\"");
    }

    /// <summary>
    /// The build output is either the .app itself or the folder that contains it, depending on how
    /// the build profile set its location.
    /// </summary>
    private static string ResolveAppBundle(string outputPath, string productName)
    {
        if (string.IsNullOrEmpty(outputPath))
        {
            return null;
        }

        if (outputPath.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
        {
            return outputPath;
        }

        var candidate = Path.Combine(outputPath, productName + ".app");
        return Directory.Exists(candidate) ? candidate : null;
    }

    /// <summary>F:\\UnityProjects\\Unity2DDemo\\Builds → /mnt/f/UnityProjects/Unity2DDemo/Builds</summary>
    private static string ToWslPath(string windowsPath)
    {
        var full = Path.GetFullPath(windowsPath);
        if (full.Length > 1 && full[1] == ':')
        {
            return "/mnt/" + char.ToLowerInvariant(full[0]) + full.Substring(2).Replace('\\', '/');
        }

        return full.Replace('\\', '/');
    }

    private static bool RunProcess(string fileName, string arguments, out string error)
    {
        error = string.Empty;
        try
        {
            var info = new ProcessStartInfo(fileName, arguments)
            {
                UseShellExecute = false,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var process = Process.Start(info);
            if (process == null)
            {
                error = "process did not start";
                return false;
            }

            error = process.StandardError.ReadToEnd();
            process.WaitForExit();
            return process.ExitCode == 0;
        }
        catch (Exception exception)
        {
            error = exception.Message;
            return false;
        }
    }
}
