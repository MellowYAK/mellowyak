// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

/// <summary>Every installed version lies in a folder of its own, and an old file or an old window can still start an old one. Whichever is started, the newest installed one runs.
/// The argument --this-version keeps the version that was started, to go back to it on purpose.</summary>
static class Newest {
    const string Stay="--this-version";
    /// <summary>Starts the same program of a newer installed version. True means that it runs now and this one has to end.</summary>
    public static bool Started(){
        try{
            var args=Environment.GetCommandLineArgs();if(args.Contains(Stay))return false;
            string here=AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'),program=Path.GetFileName(typeof(Newest).Assembly.Location);
            var packages=Path.GetDirectoryName(here);
            // Only an installed version hands over. A build that is tried from another folder runs itself.
            if(!Package(here) || !String.Equals(packages,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HeyYak","Packages"),StringComparison.OrdinalIgnoreCase))return false;
            var mine=Number(here);if(mine==null)return false;
            string best=null;long[] most=mine;
            foreach(var folder in Directory.GetDirectories(packages)){
                if(!Package(folder) || !File.Exists(Path.Combine(folder,program)))continue;
                var number=Number(folder);if(number!=null && Later(number,most)){most=number;best=folder;}
            }
            if(best==null)return false;
            // A path into this version, such as its Python, becomes the same path of the newer one.
            var pass=args.Skip(1).Select(a=>{
                if(!a.StartsWith(here+"\\",StringComparison.OrdinalIgnoreCase))return a;
                var other=best+a.Substring(here.Length);return File.Exists(other) || Directory.Exists(other)?other:a;
            });
            using(Process.Start(new ProcessStartInfo(Path.Combine(best,program),String.Join(" ",pass.Select(Quoted))){WorkingDirectory=best,UseShellExecute=false})){}
            return true;
        }catch(Exception){return false;} // Then the version that was started runs.
    }
    static bool Package(string folder){return Regex.IsMatch(Path.GetFileName(folder),"^[0-9A-F]{24}$");}
    static long[] Number(string folder){
        try{
            var found=Regex.Match(File.ReadLines(Path.Combine(folder,"VERSION.txt")).FirstOrDefault() ?? "",@"^(\d+)\.(\d+)\.(\d+)(?:-(alpha|beta|rc)\.(\d+))?(?=\s|$)");if(!found.Success)return null;
            var stage=found.Groups[4].Value;
            return new[]{Int64.Parse(found.Groups[1].Value),Int64.Parse(found.Groups[2].Value),Int64.Parse(found.Groups[3].Value),stage=="alpha"?0:stage=="beta"?1:stage=="rc"?2:3,stage==""?0:Int64.Parse(found.Groups[5].Value)};
        }catch(Exception){return null;}
    }
    static bool Later(long[] a,long[] b){for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return a[i]>b[i];return false;}
    static string Quoted(string a){
        if(a.Length>0 && a.IndexOfAny(new[]{' ','\t','"'})<0)return a;
        return "\""+Regex.Replace(Regex.Replace(a,"(\\\\*)\"","$1$1\\\""),"(\\\\+)$","$1$1")+"\"";
    }
}
