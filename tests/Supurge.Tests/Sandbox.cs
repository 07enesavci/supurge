using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Supurge.Core;

namespace Supurge.Tests
{
    /// <summary>Her test kendi geçici klasöründe çalışır.</summary>
    public sealed class Sandbox : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "supurge-" + Guid.NewGuid().ToString("N").Substring(0, 10));

        public Sandbox() => Directory.CreateDirectory(Root);

        public string At(string relative) => Path.Combine(Root, relative.Replace('/', '\\'));

        public string Write(string relative, long size = 10)
        {
            var path = At(relative);
            Directory.CreateDirectory(LongPath.Of(Path.GetDirectoryName(path)!));
            using var stream = new FileStream(LongPath.Of(path), FileMode.Create);
            stream.WriteByte((byte)'x');
            stream.SetLength(size);
            return path;
        }

        public const long Big = 2 * 1024 * 1024;

        public string NodeProject(string name)
        {
            Write(name + "/package.json");
            Write(name + "/src/index.js");
            Write(name + "/node_modules/lib/index.js", Big);
            return At(name + "/node_modules");
        }

        // Geçici klasör AppData altındadır ve program orayı taramayı reddeder; tarayıcıya kısayol yol verilir.
        public ScanResult Scan() => new Scanner().Scan(Substitute, CancellationToken.None);

        /// <summary>Aynı klasörün AppData içermeyen adı.</summary>
        public string Substitute => @"\\localhost\" + Root[0] + "$" + Root.Substring(2);

        public string[] FoundNames() => Scan().Found.Select(f => f.Path.Substring(Substitute.Length + 1)).OrderBy(p => p, StringComparer.Ordinal).ToArray();

        public void Git(string relative, string arguments)
        {
            using var git = Process.Start(new ProcessStartInfo("git", "-c user.name=t -c user.email=t@t -c core.autocrlf=false " + arguments)
                { WorkingDirectory = At(relative), UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
            var output = git.StandardError.ReadToEndAsync();
            git.StandardOutput.ReadToEnd();
            git.WaitForExit();
            if (git.ExitCode != 0) throw new InvalidOperationException("git " + arguments + ": " + output.Result);
        }

        public static void Junction(string link, string target)
        {
            using var cmd = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + target + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
            cmd.StandardOutput.ReadToEnd();
            cmd.WaitForExit();
            if (!Directory.Exists(link)) throw new InvalidOperationException("junction kurulamadı");
        }

        public void Dispose() => Disk.DeleteTree(Root);
    }
}
