using Unitoy.Core.Models;

namespace Unitoy.Core.Services;

public static class ImageResizeMath
{
    public static (int Width, int Height) ComputeTargetSize(
        int sourceWidth,
        int sourceHeight,
        int targetWidth,
        int targetHeight,
        ImageResizeMode mode,
        bool ignoreOrientation = true,
        bool shrinkOnly = false)
    {
        if (sourceWidth <= 0)
            throw new ArgumentOutOfRangeException(nameof(sourceWidth));
        if (sourceHeight <= 0)
            throw new ArgumentOutOfRangeException(nameof(sourceHeight));

        int tw = Math.Max(1, targetWidth);
        int th = Math.Max(1, targetHeight);

        if (ignoreOrientation && sourceWidth != sourceHeight && tw != th && ((sourceHeight > sourceWidth) != (th > tw)))
        {
            (tw, th) = (th, tw);
        }

        int finalW, finalH;
        switch (mode)
        {
            case ImageResizeMode.Stretch:
                finalW = tw;
                finalH = th;
                break;

            case ImageResizeMode.Fill:
            {
                double scale = Math.Max((double)tw / sourceWidth, (double)th / sourceHeight);
                finalW = Math.Max(1, (int)Math.Round(sourceWidth * scale));
                finalH = Math.Max(1, (int)Math.Round(sourceHeight * scale));
                break;
            }

            case ImageResizeMode.Fit:
            default:
            {
                double scale = Math.Min((double)tw / sourceWidth, (double)th / sourceHeight);
                finalW = Math.Max(1, (int)Math.Round(sourceWidth * scale));
                finalH = Math.Max(1, (int)Math.Round(sourceHeight * scale));
                break;
            }
        }

        if (shrinkOnly && (finalW > sourceWidth || finalH > sourceHeight))
        {
            return (sourceWidth, sourceHeight);
        }

        return (finalW, finalH);
    }
}
