namespace ImasKoreanPatcher
{
    internal sealed class IdolDramaPatchResult
    {
        public IdolDramaPatchResult() { Data = new byte[0]; }
        public byte[] Data { get; set; }
        public bool Changed { get; set; }
        public int ScbFilesScanned { get; set; }
        public int ScbFilesPatched { get; set; }
        public int MessagesScanned { get; set; }
        public int MessagesPatched { get; set; }
        public int MissingTranslations { get; set; }
    }
}
