using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace Campus {
    internal class Icon {
        [STAThread] static void Main() {
            int[] sizes={16,20,24,32,40,48,64,128,256};
            using(var w=new BinaryWriter(File.Create("Campus.ico"))) {
                w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)sizes.Length);
                var data=new MemoryStream();
                foreach (var size in sizes) {
                    var vis=new DrawingVisual();
                    using(var d=vis.RenderOpen()) d.DrawImage(Art.Mark(),new Rect(0,0,size,size));
                    var bmp=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);
                    bmp.Render(vis);
                    var png=new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bmp));
                    var temp=new MemoryStream();
                    png.Save(temp);
                    w.Write((byte)size); w.Write((byte)size); w.Write((ushort)0);
                    w.Write((ushort)1); w.Write((ushort)32); w.Write((int)temp.Length);
                    w.Write(6+sizes.Length*16+(int)data.Length);
                    temp.WriteTo(data);
                }
                w.Write(data.ToArray());
            }
        }
    }
}
