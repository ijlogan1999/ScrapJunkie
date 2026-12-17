using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Ucc
{
    static class Paths
    {
        public static string Repo, Harness, Cache, Src, Refs;

        public static void Init(string harnessDir)
        {
            Harness = Path.GetFullPath(harnessDir);
            Repo = Path.GetFullPath(Path.Combine(Harness, "..", ".."));
            Cache = Path.GetFullPath(Environment.GetEnvironmentVariable("UCC_CACHE") ?? Path.Combine(Harness, "..", ".cache"));
            Src = Path.Combine(Cache, "src");
            Refs = Path.Combine(Cache, "refs");
            Directory.CreateDirectory(Refs);
        }

        public static string NuGet(string id, string version, params string[] rest)
        {
            string root = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
            if (string.IsNullOrEmpty(root))
                root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
            string p = Path.Combine(root, id.ToLowerInvariant(), version);
            foreach (var r in rest) p = Path.Combine(p, r);
            if (!Directory.Exists(p) && !File.Exists(p))
                throw new Exception("NuGet package content not found: " + p + " (run `dotnet restore` on Tool/Ucc.csproj)");
            return p;
        }

        public static string Rel(string path)
        {
            string full = Path.GetFullPath(path);
            if (full.StartsWith(Repo + Path.DirectorySeparatorChar)) return full.Substring(Repo.Length + 1).Replace('\\', '/');
            return full.Replace('\\', '/');
        }
    }

    static class Hashing
    {
        public static string Of(IEnumerable<string> parts)
        {
            using var sha = SHA256.Create();
            var sb = new StringBuilder();
            foreach (var p in parts) sb.Append(p).Append('\n');
            return Convert.ToHexString(sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()))).Substring(0, 24);
        }

        public static string OfFiles(IEnumerable<string> files)
        {
            using var sha = SHA256.Create();
            var sb = new StringBuilder();
            foreach (var f in files.OrderBy(f => f, StringComparer.Ordinal))
                sb.Append(f).Append(':').Append(Convert.ToHexString(sha.ComputeHash(File.ReadAllBytes(f)))).Append('\n');
            return Convert.ToHexString(sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()))).Substring(0, 24);
        }
    }

    static class Log
    {
        public static bool Verbose;
        public static void Info(string s) => Console.WriteLine(s);
        public static void V(string s) { if (Verbose) Console.WriteLine(s); }
    }
}
