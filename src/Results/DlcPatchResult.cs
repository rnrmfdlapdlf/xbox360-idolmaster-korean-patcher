using System.Collections.Generic;

namespace ImasKoreanPatcher
{
    internal sealed class DlcPatchResult
    {
        public DlcPatchResult()
        {
            OutputDirectory = string.Empty;
            MissingCatalogs = new List<int>();
            OutputPackages = new List<string>();
        }

        public string OutputDirectory;
        public List<int> MissingCatalogs;
        public List<string> OutputPackages;
        public int PackagesPatched;
        public int CatalogImagesPatched;
        public int IdolDramaFilesPatched;
        public int IdolDramaMessagesScanned;
        public int IdolDramaMessagesPatched;
        public int IdolDramaMessagesMissing;
    }
}
