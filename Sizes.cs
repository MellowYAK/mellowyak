// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>The size of a model in words, the same in Yak and in Studio: the whole, and what each part of it takes.</summary>
static class Sizes {
    static double Get(Dictionary<string,object> row,string key){object v;return row.TryGetValue(key,out v) && v!=null?Convert.ToDouble(v,CultureInfo.InvariantCulture):0;}
    public static string Of(Dictionary<string,object> row,Func<string,string> L){
        Func<double,string> gb=n=>n.ToString("0.0",CultureInfo.CurrentCulture);
        var parts=new List<string>();
        foreach(string part in new[]{"model","table","eyes","draft"}){double n=Get(row,part+"_gb");if(n>0)parts.Add(String.Format(L("size."+part),gb(n)));}
        string all=String.Format(L("size.all"),gb(Get(row,"gb")));
        return parts.Count<2?all:all+": "+String.Join(" + ",parts);
    }
}
