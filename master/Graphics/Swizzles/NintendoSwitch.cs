// Nintendo Switch (Tegra X1) block-linear swizzle, one mip level at a time.
//
// Layout: the surface is split in GOBs of 64 bytes x 8 rows (512 bytes). GOBs are stacked vertically in blocks of
// "block height" GOBs; blocks are laid out left to right, then top to bottom. The block height of each mip is the
// next power of two of ceil(rows / 8), at most 16 (rows = pixel rows, or 4x4 block rows for BCn).
// Verified on The Wolf Among Us Remastered (Switch, NSX.18.3): every mip of the game's textures (BC1, BC3, A8 and
// sizes down to 1x1) has exactly the size this gives, and swizzle(deswizzle(mip)) gives back the original bytes.
//
// Deswizzle returns the linear data with its exact size (no padding), so it can go straight into a DDS mip chain.
// Swizzle returns the padded size the game stores (GetSwizzledMipSize).

using System;

namespace TTG_Tools.Graphics.Swizzles
{
    public class NintendoSwitch
    {
        private const int GobWidth = 64;   // bytes
        private const int GobHeight = 8;   // rows
        private const int GobSize = 512;
        private const int MaxBlockHeight = 16;

        // Telltale surface code -> element size. BCn elements are 4x4 blocks.
        private static bool GetFormat(int code, out int blockDim, out int bytesPerElement)
        {
            blockDim = 1;
            bytesPerElement = 0;

            switch (code)
            {
                case 0x00: bytesPerElement = 4; return true;  // ARGB8888
                case 0x04: bytesPerElement = 2; return true;  // ARGB4444
                case 0x10:                                    // A8
                case 0x11: bytesPerElement = 1; return true;  // IL8 / L8
                case 0x25: bytesPerElement = 16; return true; // RGBA 32F

                case 0x40:                                    // BC1
                case 0x43: blockDim = 4; bytesPerElement = 8; return true;  // BC4

                case 0x41:                                    // BC2
                case 0x42:                                    // BC3
                case 0x44:                                    // BC5
                case 0x45:                                    // BC6
                case 0x46: blockDim = 4; bytesPerElement = 16; return true; // BC7
            }

            return false;
        }

        private static void GetDims(int width, int height, int blockDim, out int elementsWide, out int rows)
        {
            width = Math.Max(1, width);
            height = Math.Max(1, height);
            elementsWide = (width + blockDim - 1) / blockDim;
            rows = (height + blockDim - 1) / blockDim;
        }

        private static int GetBlockHeight(int rows)
        {
            int bh = 1;
            while (bh < MaxBlockHeight && bh * GobHeight < rows) bh *= 2;
            return bh;
        }

        private static int RoundUp(int value, int multiple)
        {
            return (value + multiple - 1) / multiple * multiple;
        }

        /// <summary>True when the surface code is one this module can (de)swizzle.</summary>
        public static bool IsSupportedFormat(int code)
        {
            int b, e;
            return GetFormat(code, out b, out e);
        }

        /// <summary>Size in bytes of the linear (DDS) data of one mip.</summary>
        public static int GetLinearMipSize(int width, int height, int code)
        {
            int blockDim, bpe;
            if (!GetFormat(code, out blockDim, out bpe)) return 0;
            int ew, rows;
            GetDims(width, height, blockDim, out ew, out rows);
            return ew * rows * bpe;
        }

        /// <summary>Size in bytes of one swizzled mip as the Switch stores it (GOB and block-height padding).</summary>
        public static int GetSwizzledMipSize(int width, int height, int code)
        {
            int blockDim, bpe;
            if (!GetFormat(code, out blockDim, out bpe)) return 0;
            int ew, rows;
            GetDims(width, height, blockDim, out ew, out rows);
            int bh = GetBlockHeight(rows);
            int widthBytes = RoundUp(ew * bpe, GobWidth);
            int heightRows = RoundUp(rows, GobHeight * bh);
            return widthBytes * heightRows;
        }

        // Offset in the swizzled surface of byte x of row y.
        private static int GetAddress(int x, int y, int bh, int gobsPerRow)
        {
            int blockRow = y / (GobHeight * bh);
            int offset = blockRow * gobsPerRow * bh * GobSize
                       + (x / GobWidth) * bh * GobSize
                       + ((y % (GobHeight * bh)) / GobHeight) * GobSize;
            offset += ((x % 64) / 32) * 256 + ((y % 8) / 2) * 64 + ((x % 32) / 16) * 32 + (y % 2) * 16 + (x % 16);
            return offset;
        }

        /// <summary>
        /// deswizzle = true: swizzled mip -> linear mip (exact size). deswizzle = false: linear mip -> swizzled mip
        /// (padded size). Unknown surface codes are returned unchanged.
        /// </summary>
        public static byte[] NintendoSwizzle(byte[] content, int width, int height, int code, bool deswizzle)
        {
            int blockDim, bpe;
            if (content == null || !GetFormat(code, out blockDim, out bpe)) return content;

            int ew, rows;
            GetDims(width, height, blockDim, out ew, out rows);
            int bh = GetBlockHeight(rows);
            int widthBytes = ew * bpe;
            int gobsPerRow = RoundUp(widthBytes, GobWidth) / GobWidth;
            int linearSize = widthBytes * rows;
            int swizzledSize = GetSwizzledMipSize(width, height, code);

            byte[] result = new byte[deswizzle ? linearSize : swizzledSize];

            // 16 consecutive bytes of a row are always contiguous in a GOB, so copy in 16-byte runs.
            for (int y = 0; y < rows; y++)
            {
                for (int x = 0; x < widthBytes; x += 16)
                {
                    int run = Math.Min(16, widthBytes - x);
                    int swz = GetAddress(x, y, bh, gobsPerRow);
                    int lin = y * widthBytes + x;

                    if (deswizzle)
                    {
                        if (swz + run <= content.Length) Array.Copy(content, swz, result, lin, run);
                    }
                    else
                    {
                        if (lin + run <= content.Length) Array.Copy(content, lin, result, swz, run);
                    }
                }
            }

            return result;
        }
    }
}
