using System;

namespace ImasKoreanPatcher
{
    // Cheat option: switches the system keyboard (XamShowKeyboardUI) the game
    // opens from the Japanese keyboard to the Korean keyboard.
    //
    // The game passes the keyboard type as a flag value:
    //   0x1000 = Japanese full keyboard (original; kept when the option is off)
    //   0x2000 = Korean full keyboard (confirmed on real hardware)
    //   0x3000 (both flags) showed only the Japanese keyboard on real hardware,
    //   so one keyboard has to be chosen.
    //
    // Two places set it, and each pattern occurs once in both the original and
    // the title update default.xex:
    //   - keyboard request constructor (producer name, stage name, unit name):
    //       li r9,0x1000 / li r8,0x18
    //   - appeal text input:
    //       li r9,0x15 / mr r7,r27 / li r4,0x1000
    internal static class KeyboardLanguagePatcher
    {
        private const ushort JapaneseKeyboard = 0x1000;
        private const ushort KoreanKeyboard = 0x2000;

        private static readonly byte[] ConstructorPattern = ParseHex("3920100039000018");
        private const int ConstructorFlagOffset = 2;

        private static readonly byte[] AppealPattern = ParseHex("392000157f67db7838801000");
        private const int AppealFlagOffset = 10;

        // Returns how many of the two places were changed; 0 means both already
        // hold the Korean keyboard.
        public static int Patch(byte[] data)
        {
            int patched = 0;
            patched += PatchFlag(data, ConstructorPattern, ConstructorFlagOffset, "키보드 요청 생성자");
            patched += PatchFlag(data, AppealPattern, AppealFlagOffset, "어필 문구 입력");
            return patched;
        }

        private static int PatchFlag(byte[] data, byte[] originalPattern, int flagOffset, string name)
        {
            byte[] patchedPattern = (byte[])originalPattern.Clone();
            patchedPattern[flagOffset] = (byte)(KoreanKeyboard >> 8);
            patchedPattern[flagOffset + 1] = (byte)(KoreanKeyboard & 0xFF);

            int originalOffset = FindUnique(data, originalPattern);
            if (originalOffset >= 0)
            {
                data[originalOffset + flagOffset] = (byte)(KoreanKeyboard >> 8);
                data[originalOffset + flagOffset + 1] = (byte)(KoreanKeyboard & 0xFF);
                return 1;
            }

            if (FindUnique(data, patchedPattern) >= 0)
            {
                return 0;
            }

            throw new GameDataException("default.xex에서 키보드 종류 설정 위치를 찾을 수 없습니다: " + name);
        }

        private static int FindUnique(byte[] data, byte[] pattern)
        {
            int found = -1;
            for (int offset = 0; offset <= data.Length - pattern.Length; offset += 4)
            {
                if (!MatchesAt(data, offset, pattern))
                {
                    continue;
                }

                if (found >= 0)
                {
                    throw new GameDataException("default.xex에서 키보드 종류 설정 위치가 여러 곳입니다.");
                }

                found = offset;
            }

            return found;
        }

        private static bool MatchesAt(byte[] data, int offset, byte[] pattern)
        {
            for (int index = 0; index < pattern.Length; index++)
            {
                if (data[offset + index] != pattern[index])
                {
                    return false;
                }
            }

            return true;
        }

        private static byte[] ParseHex(string value)
        {
            byte[] result = new byte[value.Length / 2];
            for (int index = 0; index < result.Length; index++)
            {
                result[index] = Convert.ToByte(value.Substring(index * 2, 2), 16);
            }

            return result;
        }
    }
}
