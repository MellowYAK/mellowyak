// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Forms=System.Windows.Forms;
// A small sound program for practice. Its menus are the ordinary menus of Windows, and its tracks are only drawn, as in many real programs.
sealed class PracticeStudio : Forms.Form {
    readonly Func<string,string> text;readonly Action<string,string> note;
    readonly List<string> tracks=new List<string>();readonly Stack<List<string>> undone=new Stack<List<string>>(),done=new Stack<List<string>>();
    readonly Forms.StatusBar state=new Forms.StatusBar();readonly Forms.Panel sheet=new Forms.Panel();
    const string Line="-";bool changed,grid,muted;int zoom=100;string file="";
    public PracticeStudio(Func<string,string> text,Action<string,string> note){
        this.text=text;this.note=note;Text=text("studio.title");ClientSize=new Size(900,560);StartPosition=Forms.FormStartPosition.CenterScreen;MinimumSize=new Size(560,360);
        sheet.Dock=Forms.DockStyle.Fill;sheet.BackColor=Color.FromArgb(200,204,208);sheet.Paint+=Draw;sheet.Resize+=delegate {sheet.Invalidate();};
        state.Dock=Forms.DockStyle.Bottom;Controls.Add(sheet);Controls.Add(state);
        tracks.Add(text("studio.mono"));changed=true;Surprise.Watch(this,text,note); // As after a recovery: one track that was never saved.
        var menu=new Forms.MainMenu();
        var fileMenu=Top(menu,"studio.file");
        Item(fileMenu,"studio.new",Forms.Shortcut.CtrlN,delegate {if(MayLeave()){Keep();tracks.Clear();changed=false;file="";}});
        Item(fileMenu,"studio.open",Forms.Shortcut.CtrlO,delegate {var name=AskName("studio.open_title","studio.open_button");if(name!=null){Keep();tracks.Clear();tracks.Add(text("studio.mono"));file=name;changed=false;}});
        Item(fileMenu,"studio.save",Forms.Shortcut.CtrlS,delegate {Save(false);});
        Item(fileMenu,"studio.save_as",Forms.Shortcut.CtrlShiftS,delegate {Save(true);});
        var export=Sub(fileMenu,"studio.export");
        Item(export,"studio.export_wav",Forms.Shortcut.None,delegate {Tell("studio.exported_wav");});
        Item(export,"studio.export_mp3",Forms.Shortcut.None,delegate {Tell("studio.exported_mp3");});
        fileMenu.MenuItems.Add(Line);Item(fileMenu,"studio.exit",Forms.Shortcut.None,delegate {Close();});
        var edit=Top(menu,"studio.edit");
        Item(edit,"studio.undo",Forms.Shortcut.CtrlZ,delegate {Swap(done,undone);});
        Item(edit,"studio.redo",Forms.Shortcut.CtrlY,delegate {Swap(undone,done);});
        Item(edit,"studio.preferences",Forms.Shortcut.None,delegate {Preferences();});
        var view=Top(menu,"studio.view");var zoomMenu=Sub(view,"studio.zoom");
        Item(zoomMenu,"studio.zoom_in",Forms.Shortcut.None,delegate {zoom=Math.Min(400,zoom*2);});
        Item(zoomMenu,"studio.zoom_out",Forms.Shortcut.None,delegate {zoom=Math.Max(25,zoom/2);});
        Item(zoomMenu,"studio.zoom_normal",Forms.Shortcut.None,delegate {zoom=100;});
        Forms.MenuItem gridItem=null;gridItem=Item(view,"studio.grid",Forms.Shortcut.None,delegate {grid=!grid;gridItem.Checked=grid;});
        var trackMenu=Top(menu,"studio.tracks");var add=Sub(trackMenu,"studio.add_new");
        Item(add,"studio.add_mono",Forms.Shortcut.None,delegate {AddTrack("studio.mono");});
        Item(add,"studio.add_stereo",Forms.Shortcut.None,delegate {AddTrack("studio.stereo");});
        Item(add,"studio.add_label",Forms.Shortcut.None,delegate {AddTrack("studio.label");});
        Item(trackMenu,"studio.remove",Forms.Shortcut.None,delegate {if(tracks.Count>0){Keep();tracks.RemoveAt(tracks.Count-1);changed=true;}});
        Item(trackMenu,"studio.mute",Forms.Shortcut.None,delegate {muted=!muted;});
        Item(Top(menu,"studio.help"),"studio.about",Forms.Shortcut.None,delegate {Tell("studio.about_text");});
        Menu=menu;Show(null);
    }
    void Show(string action){
        state.Text=String.Format(text("studio.state"),tracks.Count,zoom,file.Length==0?text("studio.unsaved"):file)+(muted?" · "+text("studio.muted"):"");
        sheet.Invalidate();if(action!=null)note("studio",action+" tracks="+tracks.Count+" zoom="+zoom+" grid="+grid+" muted="+muted+" changed="+changed);
    }
    Forms.MenuItem Watch(Forms.MenuItem item,string path){item.Popup+=delegate {note("menu_open",path);};return item;}
    Forms.MenuItem Top(Forms.MainMenu menu,string key){return Watch(menu.MenuItems.Add(text(key)),text(key));}
    Forms.MenuItem Sub(Forms.MenuItem menu,string key){return Watch(menu.MenuItems.Add(text(key)),menu.Text+" > "+text(key));}
    Forms.MenuItem Item(Forms.MenuItem menu,string key,Forms.Shortcut keys,Action act){var item=new Forms.MenuItem(text(key),delegate {act();if(!IsDisposed)Show(key.Substring(7));},keys);menu.MenuItems.Add(item);return item;}
    void Keep(){done.Push(new List<string>(tracks));undone.Clear();}
    void Swap(Stack<List<string>> from,Stack<List<string>> to){if(from.Count==0)return;to.Push(new List<string>(tracks));tracks.Clear();tracks.AddRange(from.Pop());changed=true;}
    void AddTrack(string kind){Keep();tracks.Add(text(kind));changed=true;}
    void Tell(string key){AskBox.Practice(this,text(key),text("studio.title"));}
    bool Save(bool always){
        if(always || file.Length==0){var name=AskName("studio.save_title","studio.save_button");if(name==null)return false;file=name;}
        changed=false;return true;
    }
    // Nothing is read from or written to the disk: the name only stands for a file.
    string AskName(string title,string button){
        using(var box=Box(title,360,150)){
            box.Controls.Add(new Forms.Label {Text=text("studio.file_name"),Location=new Point(14,16),AutoSize=true});
            var field=new Forms.TextBox {Location=new Point(14,38),Width=330,MaxLength=60,AccessibleName=text("studio.file_name")};box.Controls.Add(field);
            Buttons(box,button);return Tongues.Turned(box).ShowDialog(this)==Forms.DialogResult.OK && field.Text.Trim().Length>0?field.Text.Trim():null;
        }
    }
    void Preferences(){
        using(var box=Box("studio.preferences_title",420,250)){
            box.Controls.Add(new Forms.Label {Text=text("studio.quality"),Location=new Point(14,18),AutoSize=true});
            var quality=new Forms.ComboBox {Location=new Point(180,14),Width=200,DropDownStyle=Forms.ComboBoxStyle.DropDownList,AccessibleName=text("studio.quality")};quality.Items.AddRange(new object[]{text("studio.bits_16"),text("studio.bits_24"),text("studio.bits_32")});quality.SelectedIndex=0;box.Controls.Add(quality);
            box.Controls.Add(new Forms.Label {Text=text("studio.volume"),Location=new Point(14,54),AutoSize=true});
            var volume=new Forms.NumericUpDown {Location=new Point(180,50),Width=80,Minimum=0,Maximum=100,Value=50,AccessibleName=text("studio.volume")};box.Controls.Add(volume);
            var auto=new Forms.CheckBox {Text=text("studio.autosave"),Location=new Point(16,88),AutoSize=true};box.Controls.Add(auto);
            Buttons(box,"studio.ok");if(Tongues.Turned(box).ShowDialog(this)==Forms.DialogResult.OK)note("preferences",quality.Text+" "+volume.Value+" "+auto.Checked);
        }
    }
    Forms.Form Box(string title,int width,int height){return new Forms.Form {Text=text(title),ClientSize=new Size(width,height),FormBorderStyle=Forms.FormBorderStyle.FixedDialog,StartPosition=Forms.FormStartPosition.CenterParent,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false};}
    void Buttons(Forms.Form box,string key){
        var ok=new Forms.Button {Text=text(key),DialogResult=Forms.DialogResult.OK,Size=new Size(90,28),Location=new Point(box.ClientSize.Width-204,box.ClientSize.Height-42)};
        var cancel=new Forms.Button {Text=text("studio.cancel"),DialogResult=Forms.DialogResult.Cancel,Size=new Size(90,28),Location=new Point(box.ClientSize.Width-104,box.ClientSize.Height-42)};
        box.Controls.Add(ok);box.Controls.Add(cancel);box.AcceptButton=ok;box.CancelButton=cancel;
    }
    bool MayLeave(){
        if(!changed)return true;
        var answer=AskBox.Practice(this,text("studio.save_question"),text("studio.title"),Forms.MessageBoxButtons.YesNoCancel);note("question",answer.ToString());
        return answer==Forms.DialogResult.No || answer==Forms.DialogResult.Yes && Save(false);
    }
    protected override void OnFormClosing(Forms.FormClosingEventArgs e){if(e.CloseReason!=Forms.CloseReason.WindowsShutDown && !MayLeave())e.Cancel=true;else note("studio","closed");base.OnFormClosing(e);}
    void Draw(object sender,Forms.PaintEventArgs e){
        int y=12;var g=e.Graphics;
        foreach(var name in tracks){
            g.FillRectangle(Brushes.WhiteSmoke,8,y,110,70);g.DrawString(name,Font,Brushes.Black,14,y+8);g.FillRectangle(Brushes.Gainsboro,122,y,Math.Max(10,sheet.Width-134),70);
            using(var line=new Pen(Color.FromArgb(60,90,200)))g.DrawLine(line,122,y+35,sheet.Width-12,y+35);y+=78;
        }
        if(grid)for(int x=122;x<sheet.Width;x+=Math.Max(10,zoom/2))g.DrawLine(Pens.Silver,x,0,x,sheet.Height);
    }
}
// Every press in the practice program with its length and the rest of the mouse before it.
sealed class PressFilter : Forms.IMessageFilter {
    readonly Func<string,string> text;readonly Action<string,string> note;readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();long down,moved;int place;
    public PressFilter(Action<string,string> note,Func<string,string> text){this.note=note;this.text=text;}
    public bool PreFilterMessage(ref Forms.Message m){
        if((m.Msg==0x200 || m.Msg==0xA0) && m.LParam.ToInt32()!=place){place=m.LParam.ToInt32();moved=clock.ElapsedMilliseconds;}
        if(m.Msg==0x201 || m.Msg==0x204 || m.Msg==0x203)down=clock.ElapsedMilliseconds;
        if(m.Msg==0x202 || m.Msg==0x205){var c=Forms.Control.FromHandle(m.HWnd);note("press",String.Format(text("clicks.pressed"),c==null?text("part.empty"):c is Forms.TextBox?text("part.field"):c.Text!=""?c.Text:text("part.drawing"),clock.ElapsedMilliseconds-down,Math.Max(0,down-moved)));}
        return false;
    }
}
// Serves the practice web page to this computer only. The page reports what its controls noticed.
sealed class PracticePage {
    readonly TcpListener listener;readonly Func<string,string> text;readonly Action<string,string> note;readonly string page,second,site;
    public readonly string Address;
    public PracticePage(Func<string,string> text,Action<string,string> note){
        this.text=text;this.note=note;page=Read("practice.html");second=Read("practice_second.html");site=Read("practice_site.html");
        try{listener=new TcpListener(IPAddress.Loopback,8797);listener.Start();}catch(SocketException){listener=new TcpListener(IPAddress.Loopback,0);listener.Start();}
        Address="http://127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port+"/";Serve();
    }
    public void Stop(){listener.Stop();}
    string Read(string name){
        using(var reader=new StreamReader(typeof(PracticePage).Assembly.GetManifestResourceStream(name)))
            return Regex.Replace(reader.ReadToEnd().Replace("<html>","<html lang=\""+Tongues.Code+"\" dir=\""+(Tongues.FromRight?"rtl":"ltr")+"\">"),@"\{\{([a-z_.]+)\}\}",m=>WebUtility.HtmlEncode(text(m.Groups[1].Value)));
    }
    async void Serve(){
        while(true){
            TcpClient client;try{client=await listener.AcceptTcpClientAsync();}catch(Exception){return;}
            var ignored=Answer(client);
        }
    }
    async Task Answer(TcpClient client){
        try{using(client)using(var stream=client.GetStream()){
            var buffer=new byte[16384];int size=0;string head="";
            while(size<buffer.Length){
                var read=stream.ReadAsync(buffer,size,buffer.Length-size);if(await Task.WhenAny(read,Task.Delay(4000))!=read)return;
                int got=await read;if(got==0)return;size+=got;head=Encoding.UTF8.GetString(buffer,0,size);if(head.Contains("\r\n\r\n"))break;
            }
            var path=head.Split(' ').Length>1?head.Split(' ')[1]:"/";string body="",kind="text/html; charset=utf-8",status="200 OK";
            // Only this page itself may write a note, no other site that is open in the browser.
            if(path.StartsWith("/note?")){
                if(head.StartsWith("POST ") && head.IndexOf("Origin: "+Address.TrimEnd('/')+"\r\n",StringComparison.OrdinalIgnoreCase)>0){
                    var m=Regex.Match(path,@"^/note\?t=([a-z_]{1,30})&v=([^&\s]{0,400})$");if(m.Success)note("web_"+m.Groups[1].Value,Uri.UnescapeDataString(m.Groups[2].Value));
                }else status="403 Forbidden";
                kind="text/plain";
            }
            else if(path=="/")body=page;else if(path=="/second")body=second;else if(path=="/shop" || path.StartsWith("/shop/"))body=site;else status="404 Not Found";
            var data=Encoding.UTF8.GetBytes(body);var top=Encoding.ASCII.GetBytes("HTTP/1.1 "+status+"\r\nContent-Type: "+kind+"\r\nContent-Length: "+data.Length+"\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(top,0,top.Length);await stream.WriteAsync(data,0,data.Length);
        }}catch(IOException){}catch(ObjectDisposedException){}catch(UriFormatException){}
    }
}
