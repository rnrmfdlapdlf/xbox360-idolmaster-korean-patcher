using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ImasKoreanPatcher
{
    internal sealed class XexTextPatcher
    {
        private const int MaxCandidateChars = 256;
        private const string MakotoTextId = "jp_e756c6ef2a8e66f5";
        private static readonly byte[] MakotoPointerCodePrefix = new byte[]
        {
            0x3D, 0x60,
        };
        private static readonly byte[] MakotoPointerCodeMiddle = new byte[]
        {
            0x7C, 0x7B, 0x1B, 0x78,
            0x3B, 0xAB,
        };
        private static readonly byte[] MakotoCaveAnchorPattern = new byte[]
        {
            0xDE, 0xAD, 0xBE, 0xEF, 0x00, 0x20, 0x48, 0x11,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x1A, 0xE0, 0x00, 0x00, 0x00, 0x00, 0x02, 0x57,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x80, 0x00, 0x00,
        };
        private static readonly byte[] BootLogoProjectHeightPattern = new byte[]
        {
            0x82, 0x26, 0xB3, 0x78,
            0x82, 0x26, 0x99, 0x70,
            0x82, 0x26, 0x99, 0x78,
            0x43, 0x78, 0x00, 0x00,
            0x43, 0xC2, 0x80, 0x00,
            0xC3, 0x88, 0x00, 0x00
        };
        private static readonly byte[] BootLogoProjectHeight384Pattern = new byte[]
        {
            0x82, 0x26, 0xB3, 0x78,
            0x82, 0x26, 0x99, 0x70,
            0x82, 0x26, 0x99, 0x78,
            0x43, 0xC0, 0x00, 0x00,
            0x43, 0xC2, 0x80, 0x00,
            0xC3, 0x88, 0x00, 0x00
        };
        private static readonly byte[] BootLogoProjectHeight512Pattern = new byte[]
        {
            0x82, 0x26, 0xB3, 0x78,
            0x82, 0x26, 0x99, 0x70,
            0x82, 0x26, 0x99, 0x78,
            0x44, 0x00, 0x00, 0x00,
            0x43, 0xC2, 0x80, 0x00,
            0xC3, 0x88, 0x00, 0x00
        };
        private static readonly byte[] BootLogoProjectHeightSharedPattern = new byte[]
        {
            0x43, 0x78, 0x00, 0x00,
            0x43, 0xC2, 0x80, 0x00,
            0xC3, 0x88, 0x00, 0x00,
            0x43, 0xAC, 0x00, 0x00,
            0x42, 0xC0, 0x00, 0x00,
            0xC1, 0x40, 0x00, 0x00
        };
        private static readonly byte[] BootLogoProjectHeight384SharedPattern = new byte[]
        {
            0x43, 0xC0, 0x00, 0x00,
            0x43, 0xC2, 0x80, 0x00,
            0xC3, 0x88, 0x00, 0x00,
            0x43, 0xAC, 0x00, 0x00,
            0x42, 0xC0, 0x00, 0x00,
            0xC1, 0x40, 0x00, 0x00
        };
        private static readonly byte[] BootLogoProjectHeight512SharedPattern = new byte[]
        {
            0x44, 0x00, 0x00, 0x00,
            0x43, 0xC2, 0x80, 0x00,
            0xC3, 0x88, 0x00, 0x00,
            0x43, 0xAC, 0x00, 0x00,
            0x42, 0xC0, 0x00, 0x00,
            0xC1, 0x40, 0x00, 0x00
        };
        private static readonly byte[] BootLogoProjectHeight512 = new byte[] { 0x44, 0x00, 0x00, 0x00 };
        private const int EndingProjectLogoHeightOffset = 8;
        private const int EndingProjectLogoLayoutCount = 2;
        private static readonly byte[] EndingProjectLogoName = Encoding.ASCII.GetBytes("project_imas_hd.nut\0");
        private static readonly byte[] EndingProjectLogoWidth816 = new byte[] { 0x44, 0x4C, 0x00, 0x00 };
        private static readonly byte[] EndingProjectLogoHeight248 = new byte[] { 0x43, 0x78, 0x00, 0x00 };

        // The audition category menu checks online status only when the selected category index is 5 (Special 3).
        // Jumping directly to the common selection path leaves the game's global online state and offline battle path unchanged.
        private const int SpecialAudition3GateBranchOffset = 16;
        private static readonly byte[] SpecialAudition3OnlineGatePattern = new byte[]
        {
            0x89, 0x5F, 0x00, 0xD4,
            0x2B, 0x0A, 0x00, 0x01,
            0x41, 0x9A, 0x02, 0x34,
            0x2F, 0x0B, 0x00, 0x05,
            0x40, 0x9A, 0x00, 0x14,
            0x48, 0x00, 0x29, 0xE9,
            0x54, 0x6B, 0x06, 0x3E,
            0x2B, 0x0B, 0x00, 0x00,
            0x41, 0x9A, 0x02, 0x1C
        };
        private static readonly byte[] UnconditionalBranchForward20 = new byte[] { 0x48, 0x00, 0x00, 0x14 };
        private static readonly byte[] SpecialAudition3UnlockedGatePattern = BuildSpecialAudition3UnlockedGatePattern();

        private readonly Dictionary<string, string> translations;
        private readonly HangulRemapper remapper;

        public XexTextPatcher(Dictionary<string, string> translations, HangulRemapper remapper)
        {
            this.translations = translations;
            this.remapper = remapper;
        }

        public XexPatchResult PatchExtractedRoot(string extractedRoot, string xexToolPath, string workRoot, Action<int, string> progress)
        {
            return PatchExtractedRoot(extractedRoot, xexToolPath, workRoot, true, false, false, progress);
        }

        public XexPatchResult PatchExtractedRoot(
            string extractedRoot,
            string xexToolPath,
            string workRoot,
            bool patchText,
            bool unlockSpecialAudition3,
            Action<int, string> progress)
        {
            return PatchExtractedRoot(
                extractedRoot,
                xexToolPath,
                workRoot,
                patchText,
                unlockSpecialAudition3,
                false,
                progress);
        }

        public XexPatchResult PatchExtractedRoot(
            string extractedRoot,
            string xexToolPath,
            string workRoot,
            bool patchText,
            bool unlockSpecialAudition3,
            bool addActivityStopMenu,
            Action<int, string> progress)
        {
            return PatchExtractedRoot(
                extractedRoot,
                xexToolPath,
                workRoot,
                patchText,
                unlockSpecialAudition3,
                addActivityStopMenu,
                false,
                progress);
        }

        public XexPatchResult PatchExtractedRoot(
            string extractedRoot,
            string xexToolPath,
            string workRoot,
            bool patchText,
            bool unlockSpecialAudition3,
            bool addActivityStopMenu,
            bool communicationPerfect,
            Action<int, string> progress)
        {
            return PatchExtractedRoot(
                extractedRoot,
                xexToolPath,
                workRoot,
                patchText,
                unlockSpecialAudition3,
                addActivityStopMenu,
                communicationPerfect,
                false,
                progress);
        }

        public XexPatchResult PatchExtractedRoot(
            string extractedRoot,
            string xexToolPath,
            string workRoot,
            bool patchText,
            bool unlockSpecialAudition3,
            bool addActivityStopMenu,
            bool communicationPerfect,
            bool koreanKeyboard,
            Action<int, string> progress)
        {
            XexPatchResult result = new XexPatchResult();
            result.TranslationRows = patchText ? translations.Count : 0;
            if (!patchText && !unlockSpecialAudition3 && !addActivityStopMenu && !communicationPerfect && !koreanKeyboard)
            {
                return result;
            }

            if (patchText && translations.Count == 0)
            {
                if (!unlockSpecialAudition3 && !addActivityStopMenu && !communicationPerfect && !koreanKeyboard)
                {
                    return result;
                }

                patchText = false;
            }

            string defaultXexPath = Path.Combine(extractedRoot, "default.xex");
            if (!File.Exists(defaultXexPath))
            {
                throw new FileNotFoundException("default.xex를 찾을 수 없습니다.", defaultXexPath);
            }

            if (!File.Exists(xexToolPath))
            {
                throw new FileNotFoundException("xextool.exe를 찾을 수 없습니다.", xexToolPath);
            }

            string patchWorkRoot = Path.Combine(workRoot, "xex_patch");
            Directory.CreateDirectory(patchWorkRoot);

            string decryptedPath = Path.Combine(patchWorkRoot, "default_decrypted_uncompressed.xex");
            Report(progress, 76, "default.xex 변환 중...");
            ExternalToolRunner.Run(
                xexToolPath,
                "-e d -c u -o " + ExternalToolRunner.QuoteArgument(decryptedPath) + " " + ExternalToolRunner.QuoteArgument(defaultXexPath),
                Path.GetDirectoryName(xexToolPath),
                "xextool.exe");

            if (!File.Exists(decryptedPath))
            {
                throw new FileNotFoundException("변환된 default.xex를 찾을 수 없습니다.", decryptedPath);
            }

            byte[] data = File.ReadAllBytes(decryptedPath);
            Report(progress, 78, "default.xex 레이아웃 패치 중...");
            PatchBootLogoProjectHeight(data, result);
            if (result.BootLogoLayoutPatched == 0 && result.BootLogoLayoutAlreadyPatched == 0)
            {
                throw new GameDataException("default.xex에서 필요한 레이아웃을 찾을 수 없습니다.");
            }

            PatchEndingProjectLogoHeight(data, result);

            if (patchText)
            {
                Report(progress, 78, "default.xex 문자열 패치 중...");
                PatchUtf16BeStrings(data, result);

                if (result.StringsPatched == 0)
                {
                    throw new InvalidOperationException("default.xex에 반영된 문자열이 0개입니다.");
                }
            }

            if (unlockSpecialAudition3)
            {
                Report(progress, 79, "특별 오디션 3 상시 개방 패치 중...");
                PatchSpecialAudition3Availability(data, result);
            }

            if (addActivityStopMenu)
            {
                Report(progress, 79, "활동 중단 메뉴 추가 중...");
                ActivityStopMenuPatchResult activityStopResult = ActivityStopMenuPatcher.Patch(data, remapper);
                result.ActivityStopMenusPatched = activityStopResult.MenusPatched;
                result.ActivityStopMenusAlreadyPatched = activityStopResult.MenusAlreadyPatched;
            }

            if (communicationPerfect)
            {
                Report(progress, 79, "영업 결과 퍼펙트 판정 패치 중...");
                result.CommunicationPerfect = CommunicationPerfectPatcher.Patch(data);
            }

            if (koreanKeyboard)
            {
                Report(progress, 79, "시스템 키보드를 한국어 키보드로 바꾸는 중...");
                result.KoreanKeyboardsPatched = KeyboardLanguagePatcher.Patch(data);
                result.KoreanKeyboardApplied = true;
            }

            File.WriteAllBytes(defaultXexPath, data);
            if (unlockSpecialAudition3 || addActivityStopMenu || communicationPerfect || koreanKeyboard)
            {
                Report(
                    progress,
                    80,
                    String.Format(
                        "default.xex 패치 완료: {0:N0}개 문자열, 특별 오디션 3 {1:N0}개, 활동 중단 메뉴 {2:N0}개{3}{4}",
                        result.StringsPatched,
                        result.SpecialAudition3GatesPatched,
                        result.ActivityStopMenusPatched,
                        result.CommunicationPerfect == null ? String.Empty :
                            (result.CommunicationPerfect.ResultBranchesPatched > 0 ?
                                ", 영업 결과 퍼펙트 적용" : ", 영업 결과 퍼펙트 이미 적용"),
                        koreanKeyboard ? ", 한국어 키보드 적용" : String.Empty));
            }
            else
            {
                Report(progress, 80, String.Format("default.xex 패치 완료: {0:N0}개 문자열", result.StringsPatched));
            }
            return result;
        }

        private static byte[] BuildSpecialAudition3UnlockedGatePattern()
        {
            byte[] pattern = (byte[])SpecialAudition3OnlineGatePattern.Clone();
            Buffer.BlockCopy(
                UnconditionalBranchForward20,
                0,
                pattern,
                SpecialAudition3GateBranchOffset,
                UnconditionalBranchForward20.Length);
            return pattern;
        }

        private static void PatchSpecialAudition3Availability(byte[] data, XexPatchResult result)
        {
            int originalOffset = FindPattern(data, SpecialAudition3OnlineGatePattern);
            if (originalOffset >= 0)
            {
                originalOffset = FindUniquePattern(
                    data,
                    SpecialAudition3OnlineGatePattern,
                    "특별 오디션 3 온라인 조건 코드");
                Buffer.BlockCopy(
                    UnconditionalBranchForward20,
                    0,
                    data,
                    originalOffset + SpecialAudition3GateBranchOffset,
                    UnconditionalBranchForward20.Length);
                result.SpecialAudition3GatesPatched++;
                return;
            }

            if (FindPattern(data, SpecialAudition3UnlockedGatePattern) >= 0)
            {
                FindUniquePattern(
                    data,
                    SpecialAudition3UnlockedGatePattern,
                    "패치된 특별 오디션 3 온라인 조건 코드");
                result.SpecialAudition3GatesAlreadyPatched++;
                return;
            }

            throw new GameDataException("default.xex에서 특별 오디션 3 온라인 조건 코드를 찾을 수 없습니다.");
        }

        private static void PatchBootLogoProjectHeight(byte[] data, XexPatchResult result)
        {
            int offset = FindPattern(data, BootLogoProjectHeightPattern);
            if (offset >= 0)
            {
                Buffer.BlockCopy(BootLogoProjectHeight512, 0, data, offset + 12, BootLogoProjectHeight512.Length);
                result.BootLogoLayoutPatched++;
                return;
            }

            offset = FindPattern(data, BootLogoProjectHeight384Pattern);
            if (offset >= 0)
            {
                Buffer.BlockCopy(BootLogoProjectHeight512, 0, data, offset + 12, BootLogoProjectHeight512.Length);
                result.BootLogoLayoutPatched++;
                return;
            }

            offset = FindPattern(data, BootLogoProjectHeightSharedPattern);
            if (offset >= 0)
            {
                offset = FindUniquePattern(data, BootLogoProjectHeightSharedPattern, "프로젝트 로고 높이 코드");
                Buffer.BlockCopy(BootLogoProjectHeight512, 0, data, offset, BootLogoProjectHeight512.Length);
                result.BootLogoLayoutPatched++;
                return;
            }

            offset = FindPattern(data, BootLogoProjectHeight384SharedPattern);
            if (offset >= 0)
            {
                offset = FindUniquePattern(data, BootLogoProjectHeight384SharedPattern, "프로젝트 로고 높이(384) 코드");
                Buffer.BlockCopy(BootLogoProjectHeight512, 0, data, offset, BootLogoProjectHeight512.Length);
                result.BootLogoLayoutPatched++;
                return;
            }

            if (FindPattern(data, BootLogoProjectHeight512Pattern) >= 0)
            {
                result.BootLogoLayoutAlreadyPatched++;
                return;
            }

            if (FindPattern(data, BootLogoProjectHeight512SharedPattern) >= 0)
            {
                FindUniquePattern(data, BootLogoProjectHeight512SharedPattern, "패치된 프로젝트 로고 높이 코드");
                result.BootLogoLayoutAlreadyPatched++;
            }
        }

        private static void PatchEndingProjectLogoHeight(byte[] data, XexPatchResult result)
        {
            int nameOffset = FindUniquePattern(data, EndingProjectLogoName, "엔딩 프로젝트 로고 이름");
            uint nameRuntimeAddress = FileOffsetToRuntimeAddress(data, nameOffset);
            byte[] originalPattern = BuildEndingProjectLogoLayoutPattern(nameRuntimeAddress, EndingProjectLogoHeight248);
            byte[] patchedPattern = BuildEndingProjectLogoLayoutPattern(nameRuntimeAddress, BootLogoProjectHeight512);
            List<int> originalOffsets = FindAllPatternOffsets(data, originalPattern);
            List<int> patchedOffsets = FindAllPatternOffsets(data, patchedPattern);
            if (originalOffsets.Count + patchedOffsets.Count != EndingProjectLogoLayoutCount)
            {
                throw new GameDataException(
                    String.Format(
                        "default.xex의 엔딩 프로젝트 로고 레이아웃 수가 예상과 다릅니다: 예상 {0}개, 원본 {1}개, 패치됨 {2}개",
                        EndingProjectLogoLayoutCount,
                        originalOffsets.Count,
                        patchedOffsets.Count));
            }

            for (int index = 0; index < originalOffsets.Count; index++)
            {
                Buffer.BlockCopy(
                    BootLogoProjectHeight512,
                    0,
                    data,
                    originalOffsets[index] + EndingProjectLogoHeightOffset,
                    BootLogoProjectHeight512.Length);
            }

            result.EndingLogoLayoutsPatched += originalOffsets.Count;
            result.EndingLogoLayoutsAlreadyPatched += patchedOffsets.Count;
        }

        private static byte[] BuildEndingProjectLogoLayoutPattern(uint nameRuntimeAddress, byte[] height)
        {
            byte[] pattern = new byte[12];
            WriteU32Be(pattern, 0, nameRuntimeAddress);
            Buffer.BlockCopy(EndingProjectLogoWidth816, 0, pattern, 4, EndingProjectLogoWidth816.Length);
            Buffer.BlockCopy(height, 0, pattern, 8, height.Length);
            return pattern;
        }

        private static int FindPattern(byte[] data, byte[] pattern)
        {
            if (pattern.Length == 0 || data.Length < pattern.Length)
            {
                return -1;
            }

            for (int offset = 0; offset <= data.Length - pattern.Length; offset++)
            {
                bool matched = true;
                for (int index = 0; index < pattern.Length; index++)
                {
                    if (data[offset + index] != pattern[index])
                    {
                        matched = false;
                        break;
                    }
                }

                if (matched)
                {
                    return offset;
                }
            }

            return -1;
        }

        private static List<int> FindAllPatternOffsets(byte[] data, byte[] pattern)
        {
            List<int> offsets = new List<int>();
            if (pattern.Length == 0 || data.Length < pattern.Length)
            {
                return offsets;
            }

            for (int offset = 0; offset <= data.Length - pattern.Length; offset++)
            {
                bool matched = true;
                for (int index = 0; index < pattern.Length; index++)
                {
                    if (data[offset + index] != pattern[index])
                    {
                        matched = false;
                        break;
                    }
                }

                if (matched)
                {
                    offsets.Add(offset);
                    offset += pattern.Length - 1;
                }
            }

            return offsets;
        }

        private void PatchUtf16BeStrings(byte[] data, XexPatchResult result)
        {
            List<PatchedRange> patchedRanges = new List<PatchedRange>();

            for (int offset = 0; offset + 4 <= data.Length; offset += 2)
            {
                CandidateString candidate;
                if (!TryReadCandidate(data, offset, out candidate))
                {
                    continue;
                }

                result.CandidateStringsScanned++;
                string textId = "jp_" + Sha1Prefix(candidate.Text);
                string koText;
                if (!translations.TryGetValue(textId, out koText))
                {
                    continue;
                }

                result.StringsMatched++;
                if (OverlapsAny(offset, candidate.EndOffset, patchedRanges))
                {
                    continue;
                }

                string gameText;
                try
                {
                    gameText = remapper.Apply(koText);
                }
                catch
                {
                    result.MissingRemapErrors++;
                    continue;
                }

                byte[] encoded = Encoding.BigEndianUnicode.GetBytes(gameText);
                int payloadLength = encoded.Length + 2;
                if (payloadLength > candidate.SlotBytes)
                {
                    if (String.Equals(textId, MakotoTextId, StringComparison.Ordinal))
                    {
                        PatchRelocatedMakotoString(data, offset, encoded);
                        patchedRanges.Add(new PatchedRange(offset, candidate.EndOffset));
                        result.StringsPatched++;
                        result.RelocatedStringsPatched++;
                        continue;
                    }

                    result.ReplacementsTooLong++;
                    continue;
                }

                Array.Clear(data, offset, candidate.SlotBytes);
                Buffer.BlockCopy(encoded, 0, data, offset, encoded.Length);
                patchedRanges.Add(new PatchedRange(offset, offset + candidate.SlotBytes));
                result.StringsPatched++;
            }
        }

        private static void PatchRelocatedMakotoString(byte[] data, int originalStringOffset, byte[] encoded)
        {
            byte[] payload = new byte[encoded.Length + 2];
            Buffer.BlockCopy(encoded, 0, payload, 0, encoded.Length);

            int caveAnchorOffset = FindUniquePattern(data, MakotoCaveAnchorPattern, "마코토 문자열 이동 위치 기준점");
            int relocatedStringOffset = caveAnchorOffset + MakotoCaveAnchorPattern.Length;
            if (relocatedStringOffset < 0 || relocatedStringOffset + payload.Length > data.Length)
            {
                throw new GameDataException("마코토 문자열을 옮길 위치가 default.xex 범위를 벗어납니다.");
            }

            for (int index = 0; index < payload.Length; index++)
            {
                if (data[relocatedStringOffset + index] != 0)
                {
                    throw new GameDataException("default.xex에서 마코토 문자열을 옮길 빈 공간이 비어 있지 않습니다.");
                }
            }

            uint originalRuntimeAddress = FileOffsetToRuntimeAddress(data, originalStringOffset);
            byte[] pointerPattern = BuildMakotoPointerPattern(originalRuntimeAddress);
            int pointerCodeOffset = FindUniquePattern(data, pointerPattern, "마코토 문자열 포인터 코드");
            uint relocatedRuntimeAddress = FileOffsetToRuntimeAddress(data, relocatedStringOffset);

            Buffer.BlockCopy(payload, 0, data, relocatedStringOffset, payload.Length);
            PatchLisAddiAddress(data, pointerCodeOffset, relocatedRuntimeAddress);
        }

        private static byte[] BuildMakotoPointerPattern(uint runtimeAddress)
        {
            ushort high = (ushort)((runtimeAddress + 0x8000u) >> 16);
            ushort low = (ushort)(runtimeAddress & 0xFFFFu);
            byte[] pattern = new byte[12];
            Buffer.BlockCopy(MakotoPointerCodePrefix, 0, pattern, 0, MakotoPointerCodePrefix.Length);
            WriteU16Be(pattern, 2, high);
            Buffer.BlockCopy(MakotoPointerCodeMiddle, 0, pattern, 4, MakotoPointerCodeMiddle.Length);
            WriteU16Be(pattern, 10, low);
            return pattern;
        }

        private static void PatchLisAddiAddress(byte[] data, int offset, uint runtimeAddress)
        {
            ushort high = (ushort)((runtimeAddress + 0x8000u) >> 16);
            ushort low = (ushort)(runtimeAddress & 0xFFFFu);
            WriteU16Be(data, offset + 2, high);
            WriteU16Be(data, offset + 10, low);
        }

        private static uint FileOffsetToRuntimeAddress(byte[] data, int fileOffset)
        {
            int imageOffset = FindEmbeddedPeImageOffset(data);
            int peOffset = imageOffset + ReadI32Le(data, imageOffset + 0x3C);
            int sectionCount = ReadU16Le(data, peOffset + 6);
            int optionalHeaderSize = ReadU16Le(data, peOffset + 20);
            int optionalHeaderOffset = peOffset + 24;
            if (ReadU16Le(data, optionalHeaderOffset) != 0x10B)
            {
                throw new GameDataException("default.xex 안의 실행 이미지가 PE32 형식이 아닙니다.");
            }

            uint imageBase = ReadU32Le(data, optionalHeaderOffset + 28);
            int sectionOffset = optionalHeaderOffset + optionalHeaderSize;
            for (int index = 0; index < sectionCount; index++)
            {
                int current = sectionOffset + index * 40;
                uint virtualAddress = ReadU32Le(data, current + 12);
                uint rawSize = ReadU32Le(data, current + 16);
                uint rawPointer = ReadU32Le(data, current + 20);
                long rawStart = imageOffset + rawPointer;
                long rawEnd = rawStart + rawSize;
                if (fileOffset >= rawStart && fileOffset < rawEnd)
                {
                    uint sectionOffsetInFile = (uint)(fileOffset - rawStart);
                    return imageBase + virtualAddress + sectionOffsetInFile;
                }
            }

            throw new GameDataException("default.xex 파일 위치를 실행 주소로 바꿀 수 없습니다.");
        }

        private static int FindEmbeddedPeImageOffset(byte[] data)
        {
            for (int offset = 0; offset + 0x40 <= data.Length && offset <= 0x10000; offset += 0x200)
            {
                if (data[offset] != 0x4D || data[offset + 1] != 0x5A)
                {
                    continue;
                }

                int peRelativeOffset = ReadI32Le(data, offset + 0x3C);
                int peOffset = offset + peRelativeOffset;
                if (peRelativeOffset >= 0
                    && peOffset >= offset
                    && peOffset + 4 <= data.Length
                    && data[peOffset] == 0x50
                    && data[peOffset + 1] == 0x45
                    && data[peOffset + 2] == 0
                    && data[peOffset + 3] == 0)
                {
                    return offset;
                }
            }

            throw new GameDataException("default.xex 안에서 실행 이미지(PE)를 찾을 수 없습니다.");
        }

        private static int FindUniquePattern(byte[] data, byte[] pattern, string label)
        {
            int found = FindPattern(data, pattern);
            if (found < 0)
            {
                throw new GameDataException("default.xex에서 " + label + "을(를) 찾을 수 없습니다.");
            }

            for (int offset = found + 1; offset <= data.Length - pattern.Length; offset++)
            {
                bool matched = true;
                for (int index = 0; index < pattern.Length; index++)
                {
                    if (data[offset + index] != pattern[index])
                    {
                        matched = false;
                        break;
                    }
                }

                if (matched)
                {
                    throw new GameDataException("default.xex에 " + label + "이(가) 여러 개 있습니다.");
                }
            }

            return found;
        }

        private static int ReadU16Le(byte[] data, int offset)
        {
            if (offset < 0 || offset + 2 > data.Length)
            {
                throw new GameDataException("default.xex의 실행 정보를 읽는 중 파일이 끝났습니다.");
            }

            return data[offset] | (data[offset + 1] << 8);
        }

        private static int ReadI32Le(byte[] data, int offset)
        {
            return unchecked((int)ReadU32Le(data, offset));
        }

        private static uint ReadU32Le(byte[] data, int offset)
        {
            if (offset < 0 || offset + 4 > data.Length)
            {
                throw new GameDataException("default.xex의 실행 정보를 읽는 중 파일이 끝났습니다.");
            }

            return (uint)(data[offset]
                | (data[offset + 1] << 8)
                | (data[offset + 2] << 16)
                | (data[offset + 3] << 24));
        }

        private static void WriteU16Be(byte[] data, int offset, ushort value)
        {
            data[offset] = (byte)(value >> 8);
            data[offset + 1] = (byte)value;
        }

        private static void WriteU32Be(byte[] data, int offset, uint value)
        {
            data[offset] = (byte)(value >> 24);
            data[offset + 1] = (byte)(value >> 16);
            data[offset + 2] = (byte)(value >> 8);
            data[offset + 3] = (byte)value;
        }

        private static bool TryReadCandidate(byte[] data, int offset, out CandidateString candidate)
        {
            candidate = null;
            StringBuilder builder = new StringBuilder();
            int position = offset;

            while (position + 1 < data.Length && builder.Length <= MaxCandidateChars)
            {
                int value = (data[position] << 8) | data[position + 1];
                position += 2;
                if (value == 0)
                {
                    break;
                }

                char ch = (char)value;
                if (!IsLikelyTextChar(ch))
                {
                    return false;
                }

                builder.Append(ch);
            }

            if (builder.Length == 0 || builder.Length > MaxCandidateChars || position + 1 >= data.Length)
            {
                return false;
            }

            int end = position;
            while (end + 1 < data.Length && data[end] == 0 && data[end + 1] == 0)
            {
                end += 2;
                if (end - offset > (MaxCandidateChars + 1) * 2)
                {
                    break;
                }
            }

            candidate = new CandidateString(builder.ToString(), end - offset, end);
            return true;
        }

        private static bool IsLikelyTextChar(char ch)
        {
            if (ch == '\n' || ch == '\r' || ch == '\t')
            {
                return true;
            }

            if (Char.IsSurrogate(ch) || Char.IsControl(ch))
            {
                return false;
            }

            return ch >= 0x20;
        }

        private static bool OverlapsAny(int start, int end, List<PatchedRange> ranges)
        {
            for (int index = 0; index < ranges.Count; index++)
            {
                PatchedRange range = ranges[index];
                if (!(end <= range.Start || start >= range.End))
                {
                    return true;
                }
            }

            return false;
        }

        private static string Sha1Prefix(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            using (SHA1 sha1 = SHA1.Create())
            {
                byte[] hash = sha1.ComputeHash(bytes);
                StringBuilder builder = new StringBuilder(16);
                for (int index = 0; index < 8; index++)
                {
                    builder.Append(hash[index].ToString("x2"));
                }

                return builder.ToString();
            }
        }

        private static void Report(Action<int, string> progress, int percent, string message)
        {
            if (progress != null)
            {
                progress(percent, message);
            }
        }

        private sealed class CandidateString
        {
            public readonly string Text;
            public readonly int SlotBytes;
            public readonly int EndOffset;

            public CandidateString(string text, int slotBytes, int endOffset)
            {
                Text = text;
                SlotBytes = slotBytes;
                EndOffset = endOffset;
            }
        }

        private struct PatchedRange
        {
            public readonly int Start;
            public readonly int End;

            public PatchedRange(int start, int end)
            {
                Start = start;
                End = end;
            }
        }
    }
}
