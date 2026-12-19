using System;
using System.IO;

namespace ImasKoreanPatcher
{
    internal enum GameSourceKind
    {
        Iso,
        XexFolder,
        God
    }

    // 사용자가 넣은 원본 게임: ISO 파일, XEX 폴더(default.xex가 있는 폴더), GOD 폴더 중 하나.
    internal sealed class GameSource
    {
        private const int GodSearchDepth = 4;

        private GameSource(GameSourceKind kind, string path, string godDataDirectory, string outputDirectory, string baseName)
        {
            Kind = kind;
            Path = path;
            GodDataDirectory = godDataDirectory;
            OutputDirectory = outputDirectory;
            BaseName = baseName;
        }

        public GameSourceKind Kind { get; private set; }

        // ISO: ISO 파일 / XEX 폴더: default.xex가 있는 폴더 / GOD: 헤더 파일(예: 33AE4D5D)
        public string Path { get; private set; }

        // GOD일 때만: Data0000... 이 들어 있는 폴더(예: 33AE4D5D.data)
        public string GodDataDirectory { get; private set; }

        // 결과물을 저장할 폴더(원본 옆)
        public string OutputDirectory { get; private set; }

        // 결과물 이름 앞부분(예: "The Idolmaster [4E4D07DB]")
        public string BaseName { get; private set; }

        public string KindLabel
        {
            get
            {
                switch (Kind)
                {
                    case GameSourceKind.XexFolder:
                        return "XEX";
                    case GameSourceKind.God:
                        return "GOD";
                    default:
                        return "ISO";
                }
            }
        }

        // 화면에 보여 줄 이름: ISO는 파일 이름, XEX는 폴더 이름, GOD는 GOD 폴더 이름.
        public string DisplayName
        {
            get
            {
                return Kind == GameSourceKind.God ? BaseName : System.IO.Path.GetFileName(Path);
            }
        }

        public bool Exists()
        {
            return Kind == GameSourceKind.XexFolder ? Directory.Exists(Path) : File.Exists(Path);
        }

        public static GameSource TryDetect(string path)
        {
            if (String.IsNullOrEmpty(path))
            {
                return null;
            }

            try
            {
                if (File.Exists(path))
                {
                    return DetectFromFile(System.IO.Path.GetFullPath(path));
                }

                if (Directory.Exists(path))
                {
                    return DetectFromDirectory(System.IO.Path.GetFullPath(path).TrimEnd(System.IO.Path.DirectorySeparatorChar));
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }

            return null;
        }

        private static GameSource DetectFromFile(string filePath)
        {
            string fileName = System.IO.Path.GetFileName(filePath);
            if (String.Equals(System.IO.Path.GetExtension(filePath), ".iso", StringComparison.OrdinalIgnoreCase))
            {
                return new GameSource(
                    GameSourceKind.Iso,
                    filePath,
                    null,
                    ParentOrCurrent(filePath),
                    System.IO.Path.GetFileNameWithoutExtension(filePath));
            }

            // default.xex를 넣으면 그 파일이 있는 폴더를 XEX 폴더로 본다.
            if (String.Equals(fileName, "default.xex", StringComparison.OrdinalIgnoreCase))
            {
                return CreateXexFolder(ParentOrCurrent(filePath));
            }

            // GOD 헤더 파일 옆에 "<헤더 이름>.data" 폴더가 있으면 GOD로 본다.
            if (IsGodHeader(filePath))
            {
                return CreateGod(filePath, filePath);
            }

            return null;
        }

        private static GameSource DetectFromDirectory(string directoryPath)
        {
            if (File.Exists(System.IO.Path.Combine(directoryPath, "default.xex")))
            {
                return CreateXexFolder(directoryPath);
            }

            string godHeader = FindGodHeader(directoryPath, GodSearchDepth);
            return godHeader != null ? CreateGod(godHeader, directoryPath) : null;
        }

        private static GameSource CreateXexFolder(string folderPath)
        {
            return new GameSource(
                GameSourceKind.XexFolder,
                folderPath,
                null,
                ParentOrCurrent(folderPath),
                StripSuffix(System.IO.Path.GetFileName(folderPath), "_XEX"));
        }

        // 사용자가 게임을 어떻게 정리해 두었는지 알 수 없으므로,
        // 결과물은 항상 사용자가 넣은 폴더(또는 파일)와 같은 위치에, 그 이름으로 만든다.
        private static GameSource CreateGod(string headerPath, string inputPath)
        {
            string inputName = System.IO.Path.GetFileName(inputPath);
            return new GameSource(
                GameSourceKind.God,
                headerPath,
                headerPath + ".data",
                ParentOrCurrent(inputPath),
                StripSuffix(inputName, "_GOD"));
        }

        private static bool IsGodHeader(string filePath)
        {
            string dataDirectory = filePath + ".data";
            return Directory.Exists(dataDirectory)
                && File.Exists(System.IO.Path.Combine(dataDirectory, "Data0000"));
        }

        private static string FindGodHeader(string directoryPath, int depth)
        {
            foreach (string dataDirectory in Directory.GetDirectories(directoryPath, "*.data"))
            {
                string headerPath = dataDirectory.Substring(0, dataDirectory.Length - ".data".Length);
                if (File.Exists(headerPath) && IsGodHeader(headerPath))
                {
                    return headerPath;
                }
            }

            if (depth <= 0)
            {
                return null;
            }

            foreach (string child in Directory.GetDirectories(directoryPath))
            {
                string found = FindGodHeader(child, depth - 1);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        private static string StripSuffix(string name, string suffix)
        {
            if (name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                return name.Substring(0, name.Length - suffix.Length);
            }
            return name;
        }

        private static string ParentOrCurrent(string path)
        {
            string parent = System.IO.Path.GetDirectoryName(path);
            return String.IsNullOrEmpty(parent) ? Environment.CurrentDirectory : parent;
        }
    }
}
