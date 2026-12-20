namespace ImasKoreanPatcher
{
    internal sealed class XexPatchResult
    {
        public int TranslationRows;
        public int CandidateStringsScanned;
        public int StringsMatched;
        public int StringsPatched;
        public int RelocatedStringsPatched;
        public int BootLogoLayoutPatched;
        public int BootLogoLayoutAlreadyPatched;
        public int EndingLogoLayoutsPatched;
        public int EndingLogoLayoutsAlreadyPatched;
        public int SpecialAudition3GatesPatched;
        public int SpecialAudition3GatesAlreadyPatched;
        public int ActivityStopMenusPatched;
        public int ActivityStopMenusAlreadyPatched;
        public CommunicationPerfectPatchResult CommunicationPerfect;
        public int KoreanKeyboardsPatched;
        public bool KoreanKeyboardApplied;
        public int ReplacementsTooLong;
        public int MissingRemapErrors;
    }
}
