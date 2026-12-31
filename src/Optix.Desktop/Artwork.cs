using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Rectangle = System.Windows.Shapes.Rectangle;
using Path = System.Windows.Shapes.Path;
using Line = Optix.Core.Line;
using System.IO;
using Optix.Storage;
using Optix.Core;
using Microsoft.Win32;

namespace Optix.Desktop;

static class Artwork
{
    public static ImageSource? Load(string path)
    {
        try{
            if(string.IsNullOrWhiteSpace(path)||!File.Exists(path))return null;
            using var stream=File.OpenRead(path);
            return BitmapFrame.Create(stream,BitmapCreateOptions.IgnoreImageCache,BitmapCacheOption.OnLoad);
        } catch {return null;}
    }
    static readonly Lazy<BitmapSource?> Sheet=new(()=>Load(System.IO.Path.Combine(AppContext.BaseDirectory,"assets","main_design.png")) as BitmapSource);
    public static ImageSource? Module(int i){
        var custom=Load(System.IO.Path.Combine(AppContext.BaseDirectory,"assets",i<0?"settings.png":$"module-{i}.png"));
        if(custom!=null || Sheet.Value is not {} sheet)return custom;
        var (x,y)=i switch{1=>(105,361),2=>(194,361),3=>(279,361),4=>(364,361),5=>(105,437),6=>(450,361),7=>(536,361),8=>(194,437),10=>(279,437),11=>(621,361),12=>(450,437),_=>(536,437)};
        return new CroppedBitmap(sheet,new Int32Rect((x-34)*sheet.PixelWidth/800,(y-30)*sheet.PixelHeight/500,68*sheet.PixelWidth/800,60*sheet.PixelHeight/500));
    }
    public static ImageSource? Assistant()
    {
        foreach (var p in new[] { System.IO.Path.Combine(AppContext.BaseDirectory, "assets", "assistant-mascot.png"), System.IO.Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "assets", "assistant-mascot.png"), @"G:\OPTIX\assets\assistant-mascot.png" })
            if (Load(p) is {} img) return img;
        return null;
    }
    public static ImageSource? Login()
    {
        var folder=System.IO.Path.Combine(AppContext.BaseDirectory,"assets");
        if(Load(System.IO.Path.Combine(folder,"showcase.png")) is {} custom)return custom;
        if(Load(System.IO.Path.Combine(folder,"login_design.png")) is not BitmapSource b)return null;
        return new CroppedBitmap(b,new Int32Rect(0,0,b.PixelWidth*54/100,b.PixelHeight));
    }
}

