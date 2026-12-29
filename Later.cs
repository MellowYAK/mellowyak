// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;

/// <summary>Small files that nobody waits for are written here, in their order, by one thread of its own. A busy disk then never holds the window.</summary>
static class Later {
    sealed class Job {public string Path,Text;public bool Whole;}
    static readonly BlockingCollection<Job> jobs=new BlockingCollection<Job>();
    static int open;
    static readonly ManualResetEvent idle=new ManualResetEvent(true);
    static Later(){
        var thread=new Thread(Work){IsBackground=true,Name="later"};thread.Start();
        // What was said last still arrives, but the end of the program is not held for long.
        AppDomain.CurrentDomain.ProcessExit+=delegate {idle.WaitOne(1500);};
    }
    public static void Append(string path,string text){Add(new Job {Path=path,Text=text});}
    /// <summary>Replaces the whole file.</summary>
    public static void Put(string path,string text){Add(new Job {Path=path,Text=text,Whole=true});}
    static void Add(Job job){lock(jobs){open++;idle.Reset();}jobs.Add(job);}
    static void Work(){
        foreach(var job in jobs.GetConsumingEnumerable()){
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(job.Path));
                if(job.Whole)File.WriteAllText(job.Path,job.Text);else File.AppendAllText(job.Path,job.Text);
            }catch(Exception){}
            lock(jobs){if(--open==0)idle.Set();}
        }
    }
}
