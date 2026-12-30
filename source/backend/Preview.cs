using System;
using System.IO;
using System.Threading;

namespace AdventureExport {
public static class Preview {
    public static byte[] Build(Track track,string ffmpeg,string parent,CancellationToken token) {
        string dir=Path.Combine(parent,".adventure-preview-"+Guid.NewGuid().ToString("N"));
        if(Directory.Exists(dir) || File.Exists(dir)) throw new IOException("Preview directory exists.");
        Directory.CreateDirectory(dir);
        try {
            Track copy=new Track { Input=track.Input,Member=track.Member };
            if(!String.IsNullOrWhiteSpace(copy.Member)) {
                ContainerReader.Prepare(new Batch { Tracks=new[]{copy} },dir,token);
                if(!String.IsNullOrEmpty(copy.InputError)) throw new InvalidDataException(copy.InputError);
            }
            string output=Path.Combine(dir,"preview.wav");
            Pipeline.Encode(ffmpeg,new System.Collections.Generic.List<string> {
                "-nostdin","-v","error","-n","-i",copy.Input,"-map","0:a:0","-t","12",
                "-ac","2","-ar","44100","-c:a","pcm_s16le",output
            },token);
            return File.ReadAllBytes(output);
        } finally { try { Directory.Delete(dir,true); } catch(IOException) {} catch(UnauthorizedAccessException) {} }
    }
}
}
