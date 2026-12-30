using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace AdventureExport {
// The GUI owns only this temporary directory and the worker process it starts.
public static class GuiWorker {
    public static Result[] Run(Batch batch,CancellationToken token,Action<Result> progress) {
        token.ThrowIfCancellationRequested();
        string dir=Path.Combine(Path.GetTempPath(),"adventure-worker-"+Guid.NewGuid().ToString("N"));
        if(Directory.Exists(dir) || File.Exists(dir)) throw new IOException("Worker directory exists.");
        Directory.CreateDirectory(dir);
        try {
            string input=Path.Combine(dir,"batch.json"), report=Path.Combine(dir,"report.json"), stop=Path.Combine(dir,"stop");
            File.WriteAllText(input,Pipeline.Json(batch),new UTF8Encoding(false));
            string exe=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"AdventureExport.exe");
            ProcessStartInfo si=new ProcessStartInfo(exe,String.Join(" ",Array.ConvertAll(new[]{"--worker",input,report,stop},Pipeline.Quote)));
            si.UseShellExecute=false; si.CreateNoWindow=true; si.RedirectStandardOutput=true; si.RedirectStandardError=true;
            si.StandardOutputEncoding=Encoding.UTF8; si.StandardErrorEncoding=Encoding.UTF8;
            using(Process p=new Process()) {
                p.StartInfo=si;
                p.OutputDataReceived+=delegate(object sender,DataReceivedEventArgs e) {
                    if(String.IsNullOrWhiteSpace(e.Data) || progress==null) return;
                    try { Result r=new JavaScriptSerializer().Deserialize<Result>(e.Data); if(r!=null && r.Id!=null) progress(r); }
                    catch(ArgumentException) { }
                };
                if(!p.Start()) throw new IOException("Cannot start export worker.");
                var error=p.StandardError.ReadToEndAsync(); p.BeginOutputReadLine(); bool stopped=false;
                while(!p.WaitForExit(100)) {
                    if(token.IsCancellationRequested && !stopped) { File.WriteAllText(stop,"stop"); stopped=true; }
                }
                p.WaitForExit();
                token.ThrowIfCancellationRequested();
                if(!File.Exists(report)) throw new IOException("Export worker failed: "+error.Result.Trim());
                return new JavaScriptSerializer { MaxJsonLength=16000000 }.Deserialize<Result[]>(File.ReadAllText(report,Encoding.UTF8));
            }
        } finally {
            try { Directory.Delete(dir,true); } catch(IOException) { } catch(UnauthorizedAccessException) { }
        }
    }
}
}
