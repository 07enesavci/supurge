using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Supurge.Core
{
    /// <summary>Bir klasörün içindekiler; kurallar diske yeniden bakmadan karar verir.</summary>
    public sealed class FolderView
    {
        private readonly HashSet<string> _files, _folders;

        public FolderView(string path, IEnumerable<string> files, IEnumerable<string> folders)
        {
            Path = path;
            _files = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
            _folders = new HashSet<string>(folders, StringComparer.OrdinalIgnoreCase);
        }

        public string Path { get; }
        public IEnumerable<string> Files => _files;
        public bool HasFile(params string[] names) => names.Any(_files.Contains);
        public bool HasFolder(string name) => _folders.Contains(name);
        public bool HasExtension(params string[] extensions) =>
            _files.Any(f => extensions.Any(e => f.EndsWith(e, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// Yeniden üretilebilen klasör türü. Ad tek başına yetmez: "build" adında belge klasörü de olabilir.
    /// Klasörün yanında onu yeniden üretecek proje dosyası da durmalı.
    /// </summary>
    public sealed class JunkKind
    {
        private readonly string[] _names;
        private readonly Func<FolderView, bool> _beside;
        private readonly Func<string, bool>? _inside;

        private JunkKind(string label, string restore, string[] names, Func<FolderView, bool> beside, Func<string, bool>? inside = null)
        {
            Label = label; Restore = restore; _names = names; _beside = beside; _inside = inside;
        }

        public string Label { get; }
        /// <summary>Klasör silindikten sonra nasıl geri gelir.</summary>
        public string Restore { get; }

        private static bool Node(FolderView p) => p.HasFile("package.json");
        private static bool Gradle(FolderView p) => p.HasFile("build.gradle", "build.gradle.kts", "settings.gradle", "settings.gradle.kts");
        private static bool DotNet(FolderView p) => p.HasExtension(".csproj", ".vbproj", ".fsproj");
        private static bool Python(FolderView p) => p.HasFile("requirements.txt", "pyproject.toml", "Pipfile", "setup.py", "environment.yml");
        private static string[] N(params string[] names) => names;

        public static readonly IReadOnlyList<JunkKind> All = new[]
        {
            new JunkKind("Node paketleri", "npm install", N("node_modules"), Node),
            new JunkKind("Gradle önbelleği", "Projeyi derleyince geri gelir", N(".gradle"), Gradle),
            new JunkKind("Android derlemesi", "Projeyi derleyince geri gelir", N("build", ".cxx", ".externalNativeBuild"), Gradle),
            new JunkKind("Flutter derlemesi", "flutter pub get, sonra derleme", N("build", ".dart_tool"), p => p.HasFile("pubspec.yaml")),
            new JunkKind(".NET derlemesi", "Projeyi derleyince geri gelir", N("obj", "bin"), DotNet),
            new JunkKind("Rust derlemesi", "cargo build", N("target"), p => p.HasFile("Cargo.toml")),
            new JunkKind("Maven derlemesi", "mvn package", N("target"), p => p.HasFile("pom.xml")),
            new JunkKind("CMake derlemesi", "cmake ile yeniden derleme", N("build", "cmake-build-debug", "cmake-build-release", "out"),
                p => p.HasFile("CMakeLists.txt"), inside => File.Exists(LongPath.Of(Path.Combine(inside, "CMakeCache.txt")))),
            new JunkKind("Web önbelleği", "Projeyi derleyince geri gelir", N(".next", ".nuxt", ".svelte-kit", ".parcel-cache", ".turbo", ".angular"), Node),
            new JunkKind("Web derlemesi", "npm run build", N("dist", "build"), Node),
            new JunkKind("Python ortamı", "Ortamı yeniden kur: pip install", N(".venv", "venv", "env"),
                Python, inside => File.Exists(LongPath.Of(Path.Combine(inside, "pyvenv.cfg")))),
            new JunkKind("Composer paketleri", "composer install", N("vendor"),
                p => p.HasFile("composer.json"), inside => File.Exists(LongPath.Of(Path.Combine(inside, "autoload.php")))),
            new JunkKind("Unity önbelleği", "Unity projeyi açınca geri gelir (uzun sürer)", N("Library"), p => p.HasFolder("Assets") && p.HasFolder("ProjectSettings")),
            new JunkKind("Godot önbelleği", "Godot projeyi açınca geri gelir", N(".godot"), p => p.HasFile("project.godot")),
        };

        internal static JunkKind ForLeftover() => new JunkKind("Yarım kalmış silme", "Gerek yok: silinmek üzere olan dosyalar", N(), _ => false);

        public static JunkKind? Match(FolderView parent, string name) => All.FirstOrDefault(k =>
            k._names.Contains(name, StringComparer.OrdinalIgnoreCase) && k._beside(parent) &&
            (k._inside == null || k._inside(System.IO.Path.Combine(parent.Path, name))));
    }
}
