// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Forms=System.Windows.Forms;

// The language in which Yak answers and tells what he does.
sealed partial class Yak {
    static string tongue="";
    /// <summary>A text for the person in the language of their last request, where one exists.</summary>
    static string T(string key){string own=tongue+"."+key;return tongue.Length>0 && labels.ContainsKey(own)?L(own):L(key);}
    /// <summary>A line about a step in plain words: no name of a tool, no number twice, no row of arrows. The rules know no program and no request.</summary>
    static string PlainStep(string said){
        said=PlainWords(Regex.Replace((said??"").Trim(),@"^(?:\d{1,2}[.)]\s+)+",""));
        return Regex.IsMatch(said,@"\b(?:yak|mcp)[._:][a-z0-9_.]+")?T("doing.other"):said;
    }
    /// <summary>The same for an answer in the bubble and for the voice. The conversation keeps every sign of the answer.</summary>
    static string PlainWords(string said){
        said=Regex.Replace(said??"",@"(?m)^(\s*\d{1,2}[.)])(?:\s+\d{1,2}[.)])+(?=\s)","$1");
        said=Regex.Replace(said,@"(?<=[+\-*/\u00D7\u00F7\u2212]\s*[\d.,()]+)\s*\u2192\s*(?=[-\u2212]?\d)"," = ");
        // An arrow between two places on the disk or two addresses says from where to where, so it stays.
        return String.Join("\n",said.Split('\n').Select(line=>Regex.IsMatch(line,@"[\\/]\S*\s*\u2192|\u2192\s*\S*[\\/]")?line:Regex.Replace(line,@"\s*\u2192(?!\s*\d)\s*|(?<!\d\s*)\s*\u2192\s*(?=\d)",", ")));
    }
    // The same rule as main_language in the worker: most words decide, and a few foreign names or an address do not.
    static void Tongue(string text){
        int hebrew=0,russian=0,arabic=0,latin=0;
        foreach(Match word in Regex.Matches(Regex.Replace(text,@"\S+[./\\@]\S+"," "),@"[^\W\d_]+")){char c=word.Value[0];if(c>=0x05D0 && c<=0x05EA)hebrew++;else if(c>=0x0400 && c<=0x04FF)russian++;else if(c>=0x0600 && c<=0x06FF)arabic++;else if(c<0x0250)latin++;}
        if(hebrew+russian+arabic+latin==0)return;
        int own=Math.Max(arabic,Math.Max(hebrew,russian));tongue=own>0 && !(latin>own && latin>=4)?(hebrew==own?"he":russian==own?"ru":"ar"):"en";
    }
}
