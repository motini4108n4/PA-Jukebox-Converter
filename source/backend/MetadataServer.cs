using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace AdventureExport {
internal sealed class MetadataServer : IDisposable {
    readonly object gate=new object();
    readonly Process child;
    readonly StreamWriter input;
    readonly JavaScriptSerializer json=new JavaScriptSerializer();
    bool disposed;
    internal static bool IsBundled(string writer) {
        return String.Equals(Path.GetFullPath(writer),Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tools","metadata-tag","metadata-tag.exe")),StringComparison.OrdinalIgnoreCase);
    }
    internal static void ValidateCover(string path) {
        if(String.IsNullOrWhiteSpace(path)) return;
        string ext=Path.GetExtension(path).ToLowerInvariant();
        if(ext!=".png"&&ext!=".jpg"&&ext!=".jpeg")throw new InvalidDataException("Cover must be PNG or JPEG.");
        using(var stream=File.OpenRead(path))
        using(var image=Image.FromStream(stream,true,true)) {
            if(image.RawFormat.Guid!=ImageFormat.Png.Guid&&image.RawFormat.Guid!=ImageFormat.Jpeg.Guid)throw new InvalidDataException("Cover must be PNG or JPEG.");
            if((long)image.Width*image.Height>100000000)throw new InvalidDataException("Cover too large.");
            using(var bitmap=new Bitmap(image)) { if(bitmap.Width<=0||bitmap.Height<=0)throw new InvalidDataException("Invalid cover."); }
        }
    }
    internal MetadataServer(string writer) {
        string root=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(writer),"..","..","rom-trial"));
        string py=Path.Combine(root,"python-runtime","python.exe"),script=Path.Combine(root,"metadata_cli.py");
        if(!File.Exists(py)||!File.Exists(script))throw new FileNotFoundException("Bundled metadata runtime missing.");
        var psi=new ProcessStartInfo(py,"-B " + (char)34 + script + (char)34 + " --server") {
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=root,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardOutputEncoding=new UTF8Encoding(false),StandardErrorEncoding=new UTF8Encoding(false)
        };
        psi.EnvironmentVariables["PYTHONUTF8"]="1";
        child=Process.Start(psi);
        input=new StreamWriter(child.StandardInput.BaseStream,new UTF8Encoding(false)) { AutoFlush=true };
        child.ErrorDataReceived+=(s,e)=>{};child.BeginErrorReadLine();
    }
    internal void Write(string audio,string metadata,CancellationToken token) {
        lock(gate) {
            token.ThrowIfCancellationRequested();
            if(disposed||child.HasExited)throw new IOException("Metadata runtime stopped.");
            try {
                input.WriteLine(json.Serialize(new { Audio=audio,Metadata=metadata }));
                Task<string> response=child.StandardOutput.ReadLineAsync();
                while(!response.Wait(50)) token.ThrowIfCancellationRequested();
                token.ThrowIfCancellationRequested();
                string line=response.Result;
                if(line==null)throw new IOException("Metadata runtime closed.");
                var reply=json.Deserialize<Dictionary<string,object>>(line);
                if(reply==null||!reply.ContainsKey("ok")||!Convert.ToBoolean(reply["ok"]))throw new InvalidDataException(reply!=null&&reply.ContainsKey("error")?Convert.ToString(reply["error"]):"Metadata writer failed.");
            } catch(OperationCanceledException) { CloseChild();throw; }
        }
    }
    void CloseChild() {
        if(disposed)return;
        disposed=true;
        try{if(!child.HasExited)input.WriteLine(json.Serialize(new { shutdown=true }));}catch(IOException){}catch(InvalidOperationException){}
        try{input.Close();}catch(IOException){}
        try{if(!child.HasExited&&!child.WaitForExit(3000)){child.Kill();child.WaitForExit();}}catch(InvalidOperationException){}
        catch(System.ComponentModel.Win32Exception){if(!child.HasExited)throw;}
        child.Dispose();
    }
    public void Dispose() {lock(gate)CloseChild();}
}
}
