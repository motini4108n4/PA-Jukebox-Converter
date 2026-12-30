using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
class MetadataTag {
 static string Quote(string s) {
  StringBuilder b=new StringBuilder("\"");int n=0;
  foreach(char c in s){if(c=='\\'){n++;continue;}if(c=='"'){b.Append('\\',n*2+1);b.Append('"');n=0;continue;}b.Append('\\',n);n=0;b.Append(c);}
  b.Append('\\',n*2);b.Append('"');return b.ToString();
 }
 static void ValidateCover(string path) {
    string cover=Path.GetFullPath(path);
    string ext=Path.GetExtension(cover).ToLowerInvariant();
    if(ext!=".png"&&ext!=".jpg"&&ext!=".jpeg")throw new InvalidDataException("Cover must be PNG or JPEG.");
    using(var stream=File.OpenRead(cover))
    using(var img=Image.FromStream(stream,true,true)) {
     if(img.RawFormat.Guid!=ImageFormat.Png.Guid&&img.RawFormat.Guid!=ImageFormat.Jpeg.Guid)throw new InvalidDataException("Cover must be PNG or JPEG.");
     if((long)img.Width*img.Height>100000000)throw new InvalidDataException("Cover too large.");
     using(var decoded=new Bitmap(img)) { if(decoded.Width<=0||decoded.Height<=0)throw new InvalidDataException("Invalid cover."); }
    }
 }
 static int Main(string[] args) {
  try {
   if(args.Length==2&&args[0]=="--validate-cover"){ValidateCover(args[1]);return 0;}
   if(args.Length!=2)throw new ArgumentException("Usage: metadata-tag <audio-file> <metadata-json>");
   string audio=Path.GetFullPath(args[0]),meta=Path.GetFullPath(args[1]);
   var doc=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(meta,Encoding.UTF8));
   object obj;
   if(doc.TryGetValue("Cover",out obj)&&obj!=null&&!String.IsNullOrWhiteSpace(Convert.ToString(obj)))ValidateCover(Convert.ToString(obj));
   string runtime=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","..","rom-trial"));
   string py=Path.Combine(runtime,"python-runtime","python.exe"),script=Path.Combine(runtime,"metadata_cli.py");
   var psi=new ProcessStartInfo(py,"-B "+Quote(script)+" "+Quote(audio)+" "+Quote(meta)){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=runtime,RedirectStandardError=true,RedirectStandardOutput=true};
   using(var proc=Process.Start(psi)) {
    proc.OutputDataReceived+=(s,e)=>{if(e.Data!=null)Console.WriteLine(e.Data);};
    proc.ErrorDataReceived+=(s,e)=>{if(e.Data!=null)Console.Error.WriteLine(e.Data);};
    proc.BeginOutputReadLine();proc.BeginErrorReadLine();proc.WaitForExit();return proc.ExitCode;
   }
  }catch(Exception ex){Console.Error.WriteLine(ex.Message);return 1;}
 }
}
