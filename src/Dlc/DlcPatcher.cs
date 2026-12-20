using System;
using System.Collections.Generic;
using System.IO;

namespace ImasKoreanPatcher
{
    // DLC 폴더 하나를 패치한다.
    // - 폴더 아래에서 카탈로그 1~12 패키지를 찾는다. 없는 카탈로그는 건너뛴다.
    // - 카탈로그 1~12: catNN.bna의 번역 이미지, 카탈로그 4~6: 아이도라 대사(mpd_mp01~07.bna)를 넣는다.
    // - 결과는 원본 폴더 옆 <폴더>_repacked에 같은 상대 경로로 만든다. 원본은 건드리지 않는다.
    internal sealed class DlcPatcher
    {
        public const uint IdolmasterTitleId = 0x4E4D07DB;

        // 카탈로그 번호(1~12) 순서의 패키지 파일 이름.
        private static readonly string[] PackageNames =
        {
            "2389507347999BC66C788FECFF4AE10501121B744E",
            "27B15CDCDEE8FE6BF923AB0A47D73FD3990DFD004E",
            "585DAB3875D3F4E77CC701B54A1DC6278ED11BEB4E",
            "3C033602B75B029D6F495CE761D4F02D7110BC794E",
            "019603FDB57E52F11958375205A05FF97F2726B24E",
            "511D9B839C707C1F845D965DFABCDCF87A671A444E",
            "773D8AB769E563A0BEE7067222DF783A8EE4CF794E",
            "DB63266554C0AF8E58454041DFDA963B19FCB8994E",
            "2D458DDDE41A12AFE2BD6D5934D5B99762B8F0084E",
            "F5A26ABF3D3A0E20961623099532F8C0A4E029ED4E",
            "0E2E7F2A18D9CABCD1737E693F6653FCE9674F8C4E",
            "4F6AA933E97D767730C640F47AC28C65D68882C74E",
        };

        private static readonly Dictionary<int, string[]> IdolDramaFiles = new Dictionary<int, string[]>
        {
            { 4, new[] { "mpd_mp01.bna", "mpd_mp02.bna", "mpd_mp03.bna" } },
            { 5, new[] { "mpd_mp04.bna", "mpd_mp05.bna" } },
            { 6, new[] { "mpd_mp06.bna", "mpd_mp07.bna" } },
        };

        private readonly string assetRoot;

        public DlcPatcher(string assetRoot)
        {
            this.assetRoot = assetRoot;
        }

        // 아이마스 DLC 패키지 파일 이름(카탈로그 1~12)이면 true.
        public static bool IsPackageFileName(string fileName)
        {
            return Array.IndexOf(PackageNames, (fileName ?? String.Empty).ToUpperInvariant()) >= 0;
        }

        public DlcPatchResult Patch(string dlcFolder, Action<int, string> progress, Action<string> log)
        {
            if (!Directory.Exists(dlcFolder))
            {
                throw new GameDataException("DLC 폴더가 없습니다: " + dlcFolder);
            }

            string sourceRoot = Path.GetFullPath(dlcFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            Report(progress, 0, "DLC 패키지를 찾는 중...");
            SortedDictionary<int, string> packages = FindPackages(sourceRoot);
            if (packages.Count == 0)
            {
                throw new GameDataException("이 폴더에서 아이돌마스터 DLC 패키지를 찾지 못했습니다: " + sourceRoot);
            }

            DlcPatchResult result = new DlcPatchResult();
            for (int catalog = 1; catalog <= PackageNames.Length; catalog++)
            {
                if (!packages.ContainsKey(catalog))
                {
                    result.MissingCatalogs.Add(catalog);
                }
            }

            HangulRemapper remapper = null;
            Dictionary<int, Dictionary<string, string>> translations = null;
            if (packages.ContainsKey(4) || packages.ContainsKey(5) || packages.ContainsKey(6))
            {
                Report(progress, 1, "아이도라 번역과 한글 매핑을 확인하는 중...");
                remapper = HangulRemapper.Load(Path.Combine(assetRoot, Path.Combine("Remap", "xbox_hangul_unicode_font.json")));
                translations = DlcTranslationStore.Load(Path.Combine(assetRoot, Path.Combine("Dlc", "idol_drama_translation_work.jsonl")), remapper);
            }

            string outputRoot = GetAvailableDirectoryPath(sourceRoot + "_repacked");
            result.OutputDirectory = outputRoot;
            Directory.CreateDirectory(outputRoot);
            try
            {
                int index = 0;
                foreach (KeyValuePair<int, string> package in packages)
                {
                    int start = 2 + 97 * index / packages.Count;
                    int end = 2 + 97 * (index + 1) / packages.Count;
                    PatchPackage(package.Key, package.Value, sourceRoot, outputRoot, remapper, translations, result,
                        delegate(string message) { Report(progress, start, message); });
                    Report(progress, end, "카탈로그 " + package.Key + " 완료");
                    if (log != null)
                    {
                        log("DLC 카탈로그 " + package.Key + " 패치 완료");
                    }

                    index++;
                }
            }
            catch
            {
                // 이번 실행에서 만든 출력 폴더만 지운다.
                TryDeleteDirectory(outputRoot);
                throw;
            }

            Report(progress, 100, "DLC 패치와 재검증이 끝났습니다.");
            return result;
        }

        private void PatchPackage(
            int catalog,
            string sourcePackage,
            string sourceRoot,
            string outputRoot,
            HangulRemapper remapper,
            Dictionary<int, Dictionary<string, string>> translations,
            DlcPatchResult result,
            Action<string> status)
        {
            string relativePath = sourcePackage.Substring(sourceRoot.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string outputPackage = Path.Combine(outputRoot, relativePath);
            string temporaryPackage = outputPackage + ".patching";
            Directory.CreateDirectory(Path.GetDirectoryName(outputPackage));

            status("카탈로그 " + catalog + ": 원본 DLC를 복사하는 중...");
            File.Copy(sourcePackage, temporaryPackage, true);
            try
            {
                using (StfsPackage package = new StfsPackage(temporaryPackage, IdolmasterTitleId))
                {
                    status("카탈로그 " + catalog + ": 번역 이미지를 넣는 중...");
                    PatchCatalogImages(package, catalog, result);

                    string[] dramaFiles;
                    if (IdolDramaFiles.TryGetValue(catalog, out dramaFiles))
                    {
                        Dictionary<string, string> catalogTranslations;
                        if (translations == null || !translations.TryGetValue(catalog, out catalogTranslations))
                        {
                            throw new GameDataException("카탈로그 " + catalog + "의 아이도라 번역이 없습니다.");
                        }

                        IdolDramaPatcher dramaPatcher = new IdolDramaPatcher(catalogTranslations, remapper);
                        foreach (string dramaFile in dramaFiles)
                        {
                            status("카탈로그 " + catalog + ": " + dramaFile + " 대사를 넣는 중...");
                            PatchIdolDrama(package, dramaFile, dramaPatcher, result);
                        }
                    }

                    status("카탈로그 " + catalog + ": 해시 표를 갱신하고 검증하는 중...");
                    package.UpdateHashes();
                    package.VerifyHashes();
                }

                File.Move(temporaryPackage, outputPackage);
            }
            catch
            {
                try
                {
                    if (File.Exists(temporaryPackage))
                    {
                        File.Delete(temporaryPackage);
                    }
                }
                catch (IOException)
                {
                }

                throw;
            }

            result.PackagesPatched++;
            result.OutputPackages.Add(outputPackage);
        }

        private void PatchCatalogImages(StfsPackage package, int catalog, DlcPatchResult result)
        {
            string catalogName = String.Format("cat{0:00}", catalog);
            StfsEntry entry = package.GetFile(catalogName + ".bna");
            string imageDirectory = Path.Combine(assetRoot, Path.Combine("Dlc", Path.Combine("CatalogImages", catalogName)));
            CatalogImagePatchResult imageResult = CatalogImagePatcher.Patch(package.ReadEntry(entry), imageDirectory);
            package.ReplaceEntry(entry, imageResult.Data);
            VerifyEntry(package, entry, imageResult.Data);
            result.CatalogImagesPatched += imageResult.PatchedCount;
        }

        private static void PatchIdolDrama(StfsPackage package, string dramaFile, IdolDramaPatcher dramaPatcher, DlcPatchResult result)
        {
            StfsEntry entry = package.GetFile(dramaFile);
            IdolDramaPatchResult dramaResult = dramaPatcher.PatchBna(package.ReadEntry(entry));
            if (!dramaResult.Changed)
            {
                throw new GameDataException(dramaFile + ": 번역과 맞는 대사를 하나도 찾지 못했습니다.");
            }

            package.ReplaceEntry(entry, dramaResult.Data);
            VerifyEntry(package, entry, dramaResult.Data);
            result.IdolDramaFilesPatched++;
            result.IdolDramaMessagesScanned += dramaResult.MessagesScanned;
            result.IdolDramaMessagesPatched += dramaResult.MessagesPatched;
            result.IdolDramaMessagesMissing += dramaResult.MissingTranslations;
        }

        // 쓴 내용을 다시 읽어 바이트 단위로 비교한다.
        private static void VerifyEntry(StfsPackage package, StfsEntry entry, byte[] expected)
        {
            byte[] actual = package.ReadEntry(entry);
            bool same = actual.Length == expected.Length;
            for (int i = 0; same && i < actual.Length; i++)
            {
                same = actual[i] == expected[i];
            }

            if (!same)
            {
                throw new GameDataException(entry.Name + ": DLC에 쓴 내용을 다시 읽어 보니 다릅니다.");
            }
        }

        private static SortedDictionary<int, string> FindPackages(string folder)
        {
            SortedDictionary<int, string> packages = new SortedDictionary<int, string>();
            for (int i = 0; i < PackageNames.Length; i++)
            {
                string[] matches = Directory.GetFiles(folder, PackageNames[i], SearchOption.AllDirectories);
                if (matches.Length > 1)
                {
                    throw new GameDataException("같은 DLC 패키지가 둘 이상 있습니다(카탈로그 " + (i + 1) + "): " + PackageNames[i]);
                }

                if (matches.Length == 1)
                {
                    packages.Add(i + 1, matches[0]);
                }
            }

            return packages;
        }

        // 본편 출력과 같은 규칙: 이미 있으면 _1, _2 … 를 붙인다.
        private static string GetAvailableDirectoryPath(string desiredPath)
        {
            if (!Directory.Exists(desiredPath) && !File.Exists(desiredPath))
            {
                return desiredPath;
            }

            for (int i = 1; i < 1000; i++)
            {
                string candidate = desiredPath + "_" + i.ToString();
                if (!Directory.Exists(candidate) && !File.Exists(candidate))
                {
                    return candidate;
                }
            }

            throw new IOException("DLC 출력 폴더 이름을 정할 수 없습니다: " + desiredPath);
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private static void Report(Action<int, string> progress, int percent, string message)
        {
            if (progress != null)
            {
                progress(percent, message);
            }
        }
    }
}
