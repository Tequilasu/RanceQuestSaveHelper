using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;

namespace RanceQuestSaveHelper
{
    internal static class EmbeddedUninstaller
    {
        public static void Start(string gameDirectory)
        {
            string file = Path.Combine(Path.GetTempPath(), "RanceQuestSaveHelper-Uninstall-" + Guid.NewGuid().ToString("N") + ".exe");
            try
            {
                using (var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("uninstaller"))
                {
                    if (resource == null) throw new IOException("找不到内置卸载器，请从 GitHub Releases 下载独立卸载器。");
                    using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write))
                        resource.CopyTo(output);
                }
                // The host removes the temporary executable after the uninstaller has closed.
                const string script =
                    "try { Start-Process -FilePath $env:RQS_UNINSTALL_FILE -ArgumentList '--from-helper' -Wait } " +
                    "finally { Remove-Item -LiteralPath $env:RQS_UNINSTALL_FILE }";
                string powershell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
                var start = new ProcessStartInfo(powershell,
                    "-NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)))
                {
                    UseShellExecute = false, CreateNoWindow = true
                };
                start.EnvironmentVariables["RQS_UNINSTALL_FILE"] = file;
                start.EnvironmentVariables["RQS_UNINSTALL_GAME"] = gameDirectory;
                using (Process.Start(start)) { }
            }
            catch
            {
                File.Delete(file);
                throw;
            }
        }
    }
}
