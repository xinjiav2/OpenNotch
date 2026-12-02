namespace OpenNotch.Views;
// Synthetic track artwork used only by the Windows smoke test.
internal static class DesignPreview
{
    internal static BitmapSource Artwork()
    {
        var drawing=new DrawingVisual();
        using(var context=drawing.RenderOpen())
        {
            var sky=new LinearGradientBrush(Color.FromRgb(48,35,88),Color.FromRgb(230,125,105),55);
            context.DrawRectangle(sky,null,new Rect(0,0,160,160));
            var sun=new SolidColorBrush(Color.FromRgb(255,194,139));
            context.DrawEllipse(sun,null,new Point(110,65),27,27);
            context.DrawGeometry(new SolidColorBrush(Color.FromRgb(83,66,115)),null,Geometry.Parse("M0 97 Q44 54 100 100 Q126 119 160 74 L160 160 H0 Z"));
            context.DrawGeometry(new SolidColorBrush(Color.FromRgb(42,35,72)),null,Geometry.Parse("M0 112 Q33 141 76 117 Q124 91 160 125 V160 H0 Z"));
        }
        var bitmap=new RenderTargetBitmap(160,160,96,96,PixelFormats.Pbgra32);bitmap.Render(drawing);bitmap.Freeze();return bitmap;
    }
    internal static void Save(FrameworkElement view,string filename)
    {
        int w=(int)Math.Round(view.ActualWidth),h=(int)Math.Round(view.ActualHeight);
        if(w<=0||h<=0)throw new InvalidOperationException("Preview surface did not arrange.");
        var drawing=new DrawingVisual();
        using(var c=drawing.RenderOpen())
        {
            c.PushClip(new RectangleGeometry(new Rect(0,-24,w,h+24),23,23));
            c.DrawRectangle(new VisualBrush(view),null,new Rect(0,0,w,h));
            c.Pop();
        }
        var bitmap=new RenderTargetBitmap(w*2,h*2,192,192,PixelFormats.Pbgra32);bitmap.Render(drawing);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file=File.Create(Path.Combine(AppContext.BaseDirectory,filename));encoder.Save(file);
    }
}