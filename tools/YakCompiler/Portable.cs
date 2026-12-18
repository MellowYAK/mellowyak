// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Windows.Forms;

static class Portable {
    [STAThread] static int Main(){
        var assembly=Assembly.GetExecutingAssembly();
        try{
            string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HeyYak","Packages");
            Directory.CreateDirectory(root);
            using(var data=assembly.GetManifestResourceStream("package.zip"))
            using(var hash=SHA256.Create()){
                var id=BitConverter.ToString(hash.ComputeHash(data)).Replace("-","").Substring(0,24);
                var path=Path.Combine(root,id);
                if(!Directory.Exists(path)){
                    var temp=Path.Combine(root,Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(temp);
                    try{
                        data.Position=0;
                        using(var archive=new ZipArchive(data,ZipArchiveMode.Read)){
                            archive.ExtractToDirectory(temp);
                        }
                        try{Directory.Move(temp,path);}
                        catch(IOException){if(!Directory.Exists(path))throw;}
                    }finally{if(Directory.Exists(temp))Directory.Delete(temp,true);}
                }
                Process.Start(new ProcessStartInfo(Path.Combine(path,"HeyYak.exe")){WorkingDirectory=path,UseShellExecute=false});
                return 0;
            }
        }catch(Exception error){
            using(var reader=new StreamReader(assembly.GetManifestResourceStream("en.json"))){
                var labels=new JavaScriptSerializer().Deserialize<Dictionary<string,string>>(reader.ReadToEnd());
                MessageBox.Show(labels["launchError"]+Environment.NewLine+error.GetType().Name);
            }
            return 1;
        }
    }
}
