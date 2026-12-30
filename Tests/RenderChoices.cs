// Optional standalone smoke test for the optimized installer. Compile for x64
// with System, System.Core, System.Drawing and Mono.Cecil (from BepInEx).
// Run with the path to the compiled installer and an existing output directory.
// Uses DejaVu Sans at fixed sizes. This tests the rendering method and action
// mapping in the assembly, not native Windows input, DPI layout or Steam.
using System;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

class Render
{
    static void Assert(bool check,string why) { if(!check) throw new Exception(why); }
    static void Main(string[] args)
    {
        var mod=ModuleDefinition.ReadModule(args[0]);
        var win=mod.GetType("SetupUA.Window");
        var ctor=win.Methods.First(m=>m.Name==".ctor");
        var calls=ctor.Body.Instructions.Where(i=>i.OpCode==OpCodes.Newobj && i.Operand.ToString().Contains("SetupUA.ActionChoice::.ctor")).ToArray();
        Assert(calls.Length==3,"three actions");
        string[] modes={"Install","Remove","Full"};
        var drawing=Assembly.LoadFrom(args[0]).GetType("SetupUA.ChoiceDrawing");
        var paint=drawing.GetMethod("Paint",BindingFlags.NonPublic|BindingFlags.Static);
        Assert(mod.GetType("SetupUA.ActionChoice").BaseType.FullName=="System.Windows.Forms.RadioButton","RadioButton");
        for(int i=0;i<3;i++)
        {
            var row=calls[i].Previous;
            Assert(row.OpCode.Value==OpCodes.Ldc_I4_0.Value+i,"row");
            Assert(row.Previous.Previous.Previous.OpCode.Value==OpCodes.Ldc_I4_0.Value+i,"operation");
            Assert((int)mod.GetType("SetupUA.Mode").Fields.First(f=>f.Name==modes[i]).Constant==i,"correspondence");
            Console.WriteLine(modes[i]+" -> "+row.Previous.Previous.Operand+" | "+row.Previous.Operand);
        }
        foreach(float scale in new[]{1f,1.25f,1.5f,2f})
        using(var titleFont=new Font("DejaVu Sans",14.67f*scale,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var main=new Font("DejaVu Sans",14*scale,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var note=new Font("DejaVu Sans",12.67f*scale,FontStyle.Regular,GraphicsUnit.Pixel))
        {
            for(int n=0;n<6;n++)
            using(var image=new Bitmap((int)(716*scale),(int)(210*scale)))
            using(var g=Graphics.FromImage(image))
            {
                g.Clear(Color.FromArgb(17,22,27));
                g.DrawString("Виберіть дію",titleFont,Brushes.White,30*scale,17*scale);
                for(int i=0;i<3;i++)
                {
                    string s=(string)calls[i].Previous.Previous.Previous.Operand;
                    string h=(string)calls[i].Previous.Previous.Operand;
                    var size=new Size((int)(656*scale),(int)Math.Round(42*scale));
                    var origin=new Point((int)Math.Round(30*scale),(int)Math.Round((46+i*48)*scale));
                    var state=g.Save();
                    g.TranslateTransform(origin.X,origin.Y);
                    g.SetClip(new Rectangle(Point.Empty,size));
                    bool active=n%3==i;
                    paint.Invoke(null,new object[]{g,size,s,h,main,note,active,n!=5,n==3 && i==1,n==4 && active});
                    g.Restore(state);
                    Assert(g.MeasureString(s,main).Width+g.MeasureString(h,note).Width<(656-47-16-14)*scale,"text widths");
                    var dot=image.GetPixel(origin.X+(int)Math.Round(25*size.Height/42f),origin.Y+size.Height/2);
                    Assert((dot.R>200 && dot.G>185)==(active && n!=5),"dot");
                    var edge=image.GetPixel(origin.X+size.Width/2,origin.Y);
                    Assert((edge.R>235 && edge.G>200)==(active && n!=5),"border");
                }
                image.Save(args[1]+"/choice-"+(int)(100*scale)+"-"+n+".png",ImageFormat.Png);
            }
        }
        Console.WriteLine("PASS 24 renders from the Windows binary at 100, 125, 150 and 200%. Verified all three mappings, label widths, selection dots and borders.");
    }
}
