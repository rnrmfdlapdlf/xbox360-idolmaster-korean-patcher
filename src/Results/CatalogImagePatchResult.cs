namespace ImasKoreanPatcher
{
    internal sealed class CatalogImagePatchResult
    {
        public CatalogImagePatchResult() { Data = new byte[0]; }
        public byte[] Data;
        public int PatchedCount;
    }
}
