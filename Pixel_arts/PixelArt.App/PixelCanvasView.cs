// Визуальный контрол холста: bitmap, сетка и предпросмотр штриха.
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using PixelArt.Core;

namespace PixelArt.App;
public sealed class PixelCanvasView : Control
{
    private WriteableBitmap? bitmap;
    private PixelDocument? source;
    private int zoom = 16;
    private bool grid = true;
    private (int X, int Y)[] preview = [];
    private int previewColor;
    public void Show(PixelDocument document, int pixelZoom, bool showGrid)
    {
        source = document;
        zoom = pixelZoom;
        grid = showGrid;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
        Width = document.Width * zoom;
        Height = document.Height * zoom;
        if (
            bitmap is null
            || bitmap.PixelSize.Width != document.Width
            || bitmap.PixelSize.Height != document.Height
        )
        {
            bitmap?.Dispose();
            bitmap = new WriteableBitmap(
                new PixelSize(document.Width, document.Height),
                new Vector(96, 96),
                PixelFormat.Bgra8888,
                AlphaFormat.Premul
            );
        }
        using (var locked = bitmap.Lock())
        {
            unsafe
            {
                for (var y = 0; y < document.Height; y++)
                for (var x = 0; x < document.Width; x++)
                {
                    var index = document[x, y];
                    var dst = (uint*)((byte*)locked.Address + y * locked.RowBytes) + x;
                    if (index < 0)
                    {
                        *dst = 0xffffffff;
                        continue;
                    }
                    var c = Color.Parse(document.Palette[index]);
                    *dst = 0xff000000u | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;
                }
            }
        }
        InvalidateVisual();
    }
    public void ShowPreview((int X, int Y)[] cells, int color)
    {
        preview = cells;
        previewColor = color;
        InvalidateVisual();
    }
    public override void Render(DrawingContext context)
    {
        if (bitmap is null || source is null)
            return;
        var rect = new Rect(0, 0, source.Width * zoom, source.Height * zoom);
        context.DrawImage(bitmap, new Rect(bitmap.Size), rect);
        if (preview.Length > 0 && previewColor >= 0 && previewColor < source.Palette.Count)
        {
            var brush = new SolidColorBrush(Color.Parse(source.Palette[previewColor]));
            foreach (var cell in preview)
                context.FillRectangle(brush, new Rect(cell.X * zoom, cell.Y * zoom, zoom, zoom));
        }
        if (!grid)
            return;
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(175, 35, 42, 52)), 1);
        for (var x = 1; x < source.Width; x++)
            context.DrawLine(pen, new Point(x * zoom, 0), new Point(x * zoom, rect.Height));
        for (var y = 1; y < source.Height; y++)
            context.DrawLine(pen, new Point(0, y * zoom), new Point(rect.Width, y * zoom));
    }
}
