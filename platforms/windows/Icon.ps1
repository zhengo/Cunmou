# Draw the icon locally at native Windows sizes. Only the ICO resource ships.
param([string]$Destination)
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
public static class RecorderIcon {
    static byte[] Layer(int n) {
        using(var b=new Bitmap(n,n))
        using(var g=Graphics.FromImage(b))
        using(var shape=new GraphicsPath())
        using(var red=new SolidBrush(Color.FromArgb(214,38,55)))
        using(var pen=new Pen(Color.White,2f))
        using(var png=new MemoryStream()) {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.ScaleTransform(n/32f,n/32f);
            shape.AddArc(0,0,15,15,180,90);shape.AddArc(17,0,15,15,270,90);
            shape.AddArc(17,17,15,15,0,90);shape.AddArc(0,17,15,15,90,90);
            shape.CloseFigure();g.FillPath(red,shape);
            pen.StartCap=pen.EndCap=LineCap.Round; pen.LineJoin=LineJoin.Round;
            for(int i=0;i<4;i++) {
                g.DrawLines(pen,new Point[]{new Point(7,12),new Point(7,7),new Point(12,7)});
                g.TranslateTransform(32,0);g.RotateTransform(90);
            }
            g.FillEllipse(Brushes.White,10.5f,10.5f,11,11);
            b.Save(png,ImageFormat.Png);return png.ToArray();
        }
    }
    public static void Save(string file) {
        int[] sizes={16,24,32,48,64,256};
        using(var w=new BinaryWriter(File.Create(file))) {
            w.Write((short)0);w.Write((short)1);w.Write((short)sizes.Length);
            int offset=6+16*sizes.Length;
            byte[][] layers=Array.ConvertAll(sizes,Layer);
            for(int i=0;i<sizes.Length;i++){
                w.Write((byte)sizes[i]);w.Write((byte)sizes[i]);w.Write((short)0);
                w.Write((short)1);w.Write((short)32);w.Write(layers[i].Length);
                w.Write(offset);offset+=layers[i].Length;
            }
            foreach(var layer in layers)w.Write(layer);
        }
    }
}
"@
[RecorderIcon]::Save($Destination)
