using System;
using System.Collections.Generic;
using System.IO;

namespace ImasKoreanPatcher
{
    internal static class FontPatchRunner
    {
        private const int CellWidth = 27;
        private const int CellHeight = 27;
        private const int FontSize = 24;
        private const int CommonBaselineY = 20;

        // Symbols redrawn in their own NFH slot with the Korean TTF so they match
        // the Hangul glyphs instead of keeping the original Japanese shape.
        // Same list as TTF_SYMBOL_CHARS in tools/patch_font_punctuation_positions.py:
        // each glyph fits its original atlas box and no emoticon mixes it with an
        // unconvertible character. U+00A7 is left out because its box overlaps the
        // area the game reads for the patched tilde. U+2026 is left out because the
        // TTF dots are narrower than the original and leave gaps in "……".
        private const string TtfSymbolChars =
            "?!？！『』「」" +   // ? ! ？ ！ 『 』 「 」
            ",，■─━" +                 // , ， ■ ─ ━
            "＊⇒’＆[]$";                // ＊ ⇒ ’ ＆ [ ] $

        // Hangul donor glyphs mostly have NFH bearing Y 22. Shifting by each
        // symbol's own bearing puts its baseline on the Hangul screen baseline.
        private const int DonorBearingY = 22;

        public static void PatchExtractedRoot(string extractedRoot, string assetRoot, string workRoot, Action<int, string> progress)
        {
            string initialTempBna = Path.Combine(extractedRoot, Path.Combine("root", Path.Combine("initialTemp", "initialTemp.bna")));
            string initialFixBna = Path.Combine(extractedRoot, Path.Combine("root", Path.Combine("initialFix", "initialFix.bna")));
            string remapPath = Path.Combine(assetRoot, Path.Combine("Remap", "xbox_hangul_unicode_font.json"));
            string fontPath = Path.Combine(assetRoot, Path.Combine("Fonts", "title_Medium.ttf"));

            RequireFile(initialTempBna, "initialTemp.bna");
            RequireFile(initialFixBna, "initialFix.bna");
            RequireFile(remapPath, "xbox_hangul_unicode_font.json");
            RequireFile(fontPath, "title_Medium.ttf");

            Report(progress, 82, "\ud3f0\ud2b8 \ud328\uce58 \uc900\ube44 \uc911...");
            BnaArchive initialTemp = BnaArchive.Load(initialTempBna);
            BnaArchive initialFix = BnaArchive.Load(initialFixBna);
            byte[] nutData = initialTemp.ReadEntry("root/font/font27.nut");
            byte[] nfhData = initialFix.ReadEntry("root/initialFix/font27.nfh");

            Report(progress, 84, "\ud55c\uae00 \uae00\ub9ac\ud504 \ub80c\ub354\ub9c1 \uc911...");
            byte[] patchedNut = PatchFontNut(nutData, nfhData, remapPath, fontPath);

            Report(progress, 87, "\ud328\uce58\ub41c \ud3f0\ud2b8\ub97c BNA\uc5d0 \uc801\uc6a9 \uc911...");
            initialTemp.ReplaceEntry("root/font/font27.nut", patchedNut);
            initialTemp.Save(initialTempBna);

            Report(progress, 88, "font27.nfh 한자 기록을 표준 유니코드 한글로 바꾸는 중...");
            PatchFontNfh(initialFixBna, nfhData, remapPath);
            Report(progress, 89, "\ud3f0\ud2b8 \ud328\uce58 \uc644\ub8cc");
        }

        // Text is written as standard Unicode Hangul. The unused kanji records that
        // hold the Hangul glyph cells get the Hangul code points.
        private static void PatchFontNfh(string initialFixBna, byte[] nfhData, string remapPath)
        {
            HangulFontRemap remap = HangulFontRemap.Load(remapPath);
            int moved;
            byte[] patchedNfh = NfhUnicodeGlyphBuilder.MoveToHangul(nfhData, remap.Entries, out moved);
            if (moved == 0)
            {
                throw new GameDataException("font27.nfh에 표준 유니코드 한글 기록을 하나도 넣지 못했습니다.");
            }

            BnaContainer bna = BnaContainer.Parse(File.ReadAllBytes(initialFixBna));
            BnaContainerEntry nfhEntry = null;
            foreach (BnaContainerEntry entry in bna.Entries)
            {
                if (String.Equals(entry.Path, "root/initialFix/font27.nfh", StringComparison.OrdinalIgnoreCase))
                {
                    nfhEntry = entry;
                    break;
                }
            }

            if (nfhEntry == null)
            {
                throw new GameDataException("initialFix.bna에서 font27.nfh를 찾을 수 없습니다.");
            }

            nfhEntry.Data = patchedNfh;
            File.WriteAllBytes(initialFixBna, bna.Rebuild());
        }

        private static byte[] PatchFontNut(byte[] nutBytes, byte[] nfhBytes, string remapPath, string fontPath)
        {
            byte[] output = new byte[nutBytes.Length];
            Buffer.BlockCopy(nutBytes, 0, output, 0, nutBytes.Length);

            NfhFont nfh = NfhFont.Parse(nfhBytes);
            NutTexture texture = NutTexture.Parse(output);
            HangulFontRemap remap = HangulFontRemap.Load(remapPath);
            Dictionary<int, byte[]> alphaPages = new Dictionary<int, byte[]>();
            Dictionary<int, HashSet<int>> dirtyBlocks = new Dictionary<int, HashSet<int>>();
            List<PendingGlyphDraw> pendingDraws = new List<PendingGlyphDraw>();
            List<GuardRect> guardRects = new List<GuardRect>();

            using (GlyphAlphaRenderer renderer = new GlyphAlphaRenderer(fontPath, FontSize))
            {
                foreach (HangulFontRemapEntry entry in remap.Entries)
                {
                    if (entry.DonorRecordIndex < 0 || entry.DonorRecordIndex >= nfh.GlyphCount)
                    {
                        continue;
                    }

                    NfhGlyph glyph = nfh.GetGlyph(entry.DonorRecordIndex);
                    NutTexturePage page = texture.GetPage(glyph.PageIndex);
                    if (page == null)
                    {
                        continue;
                    }

                    // The game reads (box + 1) x (box + 1) texels from x, y (draw code at
                    // 0x8212CB70), so exactly that area is cleared and drawn. Clearing less
                    // leaves edges of the old kanji as white dots; touching more damages
                    // neighbouring glyphs, which sit 2-3 texels away.
                    int x = glyph.X;
                    int y = glyph.Y;
                    int readWidth = Math.Min(glyph.AtlasWidth, CellWidth);
                    int readHeight = Math.Min(glyph.AtlasHeight, CellHeight);
                    if (x < 0 || y < 0 || x + glyph.AtlasWidth > page.Width || y + glyph.AtlasHeight > page.Height)
                    {
                        throw new GameDataException("한글 글꼴 표의 칸이 텍스처 밖에 있습니다: " + entry.Hangul);
                    }

                    byte[] rendered = renderer.RenderCellAtBaseline(
                        entry.Render,
                        CellWidth,
                        CellHeight,
                        entry.RenderXAdjust + entry.PlacementXAdjust,
                        CommonBaselineY);
                    if (HasInkOutside(rendered, CellWidth, CellHeight, readWidth, readHeight))
                    {
                        throw new GameDataException("한글 글리프가 칸보다 커서 잘립니다: " + entry.Hangul);
                    }

                    byte[] visible = AlphaBitmap.CropFromPage(rendered, CellWidth, 0, 0, readWidth, readHeight);
                    pendingDraws.Add(new PendingGlyphDraw(page, x, y, readWidth, readHeight, visible));
                    guardRects.Add(new GuardRect(page, x, y, x + glyph.AtlasWidth, y + glyph.AtlasHeight));
                    AddDirtyBlocks(GetDirtyBlocks(page.Index, dirtyBlocks), page, x, y, glyph.AtlasWidth, glyph.AtlasHeight);
                }

                AddTtfSymbolPatches(output, nfh, texture, renderer, alphaPages, dirtyBlocks, pendingDraws);
            }

            AddCenteredTildePatch(output, nfh, texture, alphaPages, dirtyBlocks, pendingDraws);

            if (pendingDraws.Count == 0)
            {
                throw new GameDataException("font27.nut에 한글 글자를 하나도 넣지 못했습니다.");
            }

            for (int index = 0; index < guardRects.Count; index++)
            {
                GuardRect rect = guardRects[index];
                byte[] alpha = GetAlphaPage(output, rect.Page, alphaPages);
                AlphaBitmap.ClearRect(alpha, rect.Page.Width, rect.Page.Height, rect.Left, rect.Top, rect.Right, rect.Bottom);
            }

            for (int index = 0; index < pendingDraws.Count; index++)
            {
                PendingGlyphDraw draw = pendingDraws[index];
                byte[] alpha = GetAlphaPage(output, draw.Page, alphaPages);
                AlphaBitmap.PasteToPage(alpha, draw.Page.Width, draw.X, draw.Y, draw.Width, draw.Height, draw.Alpha);
            }

            foreach (KeyValuePair<int, byte[]> pageAlpha in alphaPages)
            {
                NutTexturePage page = texture.GetPage(pageAlpha.Key);
                Bc3Dxt3Codec.EncodeDxt3Alpha(output, page.DataOffset, page.Width, page.Height, pageAlpha.Value, GetDirtyBlocks(page.Index, dirtyBlocks), true);
            }

            return output;
        }

        private static bool HasInkOutside(byte[] alpha, int width, int height, int keepWidth, int keepHeight)
        {
            for (int row = 0; row < height; row++)
            {
                for (int column = 0; column < width; column++)
                {
                    if ((row >= keepHeight || column >= keepWidth) && alpha[row * width + column] != 0)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static void AddTtfSymbolPatches(
            byte[] output,
            NfhFont nfh,
            NutTexture texture,
            GlyphAlphaRenderer renderer,
            Dictionary<int, byte[]> alphaPages,
            Dictionary<int, HashSet<int>> dirtyBlocks,
            List<PendingGlyphDraw> pendingDraws)
        {
            foreach (char symbol in TtfSymbolChars)
            {
                NfhGlyph glyph = nfh.FindGlyph(symbol);
                if (glyph == null)
                {
                    throw new GameDataException("게임 글꼴에 기호 글자(U+" + ((int)symbol).ToString("X4") + ")가 없습니다.");
                }

                NutTexturePage page = texture.GetPage(glyph.PageIndex);
                if (page == null)
                {
                    throw new GameDataException("게임 글꼴의 기호 글자가 없는 텍스처 페이지를 가리킵니다.");
                }

                int x = glyph.X;
                int y = glyph.Y;
                int width = glyph.AtlasWidth;
                int height = glyph.AtlasHeight;
                if (x < 0 || y < 0 || x + width > page.Width || y + height > page.Height)
                {
                    throw new GameDataException("게임 글꼴의 기호 글자가 텍스처 페이지 범위를 벗어납니다.");
                }

                int baselineY = glyph.BearingY - DonorBearingY + CommonBaselineY;
                byte[] rendered = renderer.RenderInBoxAtBaseline(symbol, width, height, baselineY);
                byte[] alpha = GetAlphaPage(output, page, alphaPages);
                pendingDraws.Add(new PendingGlyphDraw(page, x, y, width, height, rendered));
                AddDirtyBlocks(GetDirtyBlocks(page.Index, dirtyBlocks), page, x, y, width, height);
                AlphaBitmap.PasteToPage(alpha, page.Width, x, y, width, height, rendered);
            }
        }

        private static void AddCenteredTildePatch(
            byte[] output,
            NfhFont nfh,
            NutTexture texture,
            Dictionary<int, byte[]> alphaPages,
            Dictionary<int, HashSet<int>> dirtyBlocks,
            List<PendingGlyphDraw> pendingDraws)
        {
            NfhGlyph glyph = nfh.FindGlyph('~');
            if (glyph == null)
            {
                throw new GameDataException("게임 글꼴에 물결표(U+007E) 글자가 없습니다.");
            }

            NutTexturePage page = texture.GetPage(glyph.PageIndex);
            if (page == null)
            {
                throw new GameDataException("게임 글꼴의 물결표 글자가 없는 텍스처 페이지를 가리킵니다.");
            }

            int x = glyph.BitmapX;
            int y = glyph.Y;
            int width = glyph.BitmapWidth;
            int height = glyph.BitmapHeight;
            if (x < 0 || y < 0 || x + width > page.Width || y + height > page.Height)
            {
                throw new GameDataException("게임 글꼴의 물결표 글자가 텍스처 페이지 범위를 벗어납니다.");
            }

            byte[] centeredTilde = GlyphAlphaRenderer.RenderCenteredTilde(width, height);
            byte[] alpha = GetAlphaPage(output, page, alphaPages);
            pendingDraws.Add(new PendingGlyphDraw(page, x, y, width, height, centeredTilde));
            AddDirtyBlocks(GetDirtyBlocks(page.Index, dirtyBlocks), page, x, y, width, height);
            AlphaBitmap.PasteToPage(alpha, page.Width, x, y, width, height, centeredTilde);
        }

        private static byte[] GetAlphaPage(byte[] nutData, NutTexturePage page, Dictionary<int, byte[]> alphaPages)
        {
            byte[] alpha;
            if (!alphaPages.TryGetValue(page.Index, out alpha))
            {
                alpha = Bc3Dxt3Codec.DecodeDxt3Alpha(nutData, page.DataOffset, page.Width, page.Height);
                alphaPages[page.Index] = alpha;
            }

            return alpha;
        }

        private static HashSet<int> GetDirtyBlocks(int pageIndex, Dictionary<int, HashSet<int>> dirtyBlocks)
        {
            HashSet<int> blocks;
            if (!dirtyBlocks.TryGetValue(pageIndex, out blocks))
            {
                blocks = new HashSet<int>();
                dirtyBlocks[pageIndex] = blocks;
            }

            return blocks;
        }

        private static void AddDirtyBlocks(HashSet<int> dirtyBlocks, NutTexturePage page, int x, int y, int width, int height)
        {
            int left = Math.Max(0, x);
            int top = Math.Max(0, y);
            int right = Math.Min(page.Width - 1, x + width - 1);
            int bottom = Math.Min(page.Height - 1, y + height - 1);
            int blocksWide = page.Width / 4;
            for (int blockY = top / 4; blockY <= bottom / 4; blockY++)
            {
                for (int blockX = left / 4; blockX <= right / 4; blockX++)
                {
                    dirtyBlocks.Add(blockY * blocksWide + blockX);
                }
            }
        }

        private static void RequireFile(string path, string label)
        {
            if (!File.Exists(path))
            {
                throw new FileNotFoundException(label + "을(를) 찾을 수 없습니다.", path);
            }
        }

        private static void Report(Action<int, string> progress, int percent, string message)
        {
            if (progress != null)
            {
                progress(percent, message);
            }
        }

        private sealed class PendingGlyphDraw
        {
            public readonly NutTexturePage Page;
            public readonly int X;
            public readonly int Y;
            public readonly int Width;
            public readonly int Height;
            public readonly byte[] Alpha;

            public PendingGlyphDraw(NutTexturePage page, int x, int y, int width, int height, byte[] alpha)
            {
                Page = page;
                X = x;
                Y = y;
                Width = width;
                Height = height;
                Alpha = alpha;
            }
        }

        private sealed class GuardRect
        {
            public readonly NutTexturePage Page;
            public readonly int Left;
            public readonly int Top;
            public readonly int Right;
            public readonly int Bottom;

            public GuardRect(NutTexturePage page, int left, int top, int right, int bottom)
            {
                Page = page;
                Left = left;
                Top = top;
                Right = right;
                Bottom = bottom;
            }
        }
    }
}
