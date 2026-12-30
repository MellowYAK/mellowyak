// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using IO=System.IO;
using Forms=System.Windows.Forms;
// Practice files are real files in a temporary folder of their own, so that a path works as in any other program. The folder goes when its window closes.
sealed class PracticeDisk {
    public readonly string Root;readonly string home;
    public readonly SortedDictionary<string,string> Files=new SortedDictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    public readonly SortedSet<string> Folders=new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly Action<string,string> note;
    public PracticeDisk(Action<string,string> note,Func<string,string> text){
        this.note=note;home=IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Temp","HeyYak-Practice",Guid.NewGuid().ToString("N").Substring(0,8));Root=IO.Path.Combine(home,text("pfiles.root"));
        IO.Directory.CreateDirectory(IO.Path.Combine(Root,"Pictures"));IO.File.WriteAllText(Full("plan.txt"),text("pfiles.plan_text"));IO.File.WriteAllText(Full("list.txt"),text("pfiles.list_text"));Look();
    }
    string Full(string path){return IO.Path.Combine(Root,path);}
    string seen="";
    // The folder itself is the truth, also when something was changed there from outside.
    public bool Look(){
        try{
            var files=IO.Directory.GetFiles(Root,"*",IO.SearchOption.AllDirectories).Take(200).ToDictionary(f=>f.Substring(Root.Length+1),f=>IO.File.ReadAllText(f));
            var folders=IO.Directory.GetDirectories(Root).Select(f=>f.Substring(Root.Length+1)).ToList();
            var now=String.Join(" | ",folders.Select(f=>f+"\\").Concat(files.OrderBy(f=>f.Key,StringComparer.OrdinalIgnoreCase).Select(f=>f.Key+"="+f.Value.Trim().Replace("\r"," ").Replace("\n"," "))));
            if(now==seen)return false;seen=now;Files.Clear();foreach(var f in files)Files[f.Key]=f.Value;Folders.Clear();foreach(var f in folders)Folders.Add(f);note("disk_state",now);return true;
        }catch(IO.IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
    public void Drop(string folder){try{IO.Directory.Delete(Full(folder));}catch(IO.IOException){}Look();}
    public void Remove(){try{IO.Directory.Delete(home,true);}catch(IO.IOException){}catch(UnauthorizedAccessException){}}
    public static bool Valid(string name){return name.Length>0 && name.Length<60 && name.IndexOfAny("\\/:*?\"<>|".ToCharArray())<0;}
    public void Write(string path,string text){IO.File.WriteAllText(Full(path),text);note("disk_write",path+"="+text.Trim());Look();}
    public bool Make(string name){if(!Valid(name) || Folders.Contains(name) || Files.ContainsKey(name))return false;IO.Directory.CreateDirectory(Full(name));note("disk_folder",name);Look();return true;}
    public bool Move(string from,string to){
        if(!Files.ContainsKey(from))return false;var name=from.Substring(from.LastIndexOf('\\')+1);
        var target=to=="" || to=="."?name:Folders.Contains(to)?to+"\\"+name:to;var parent=target.Contains("\\")?target.Substring(0,target.LastIndexOf('\\')):"";
        if(parent!="" && !Folders.Contains(parent) || Files.ContainsKey(target) || Folders.Contains(target))return false;
        try{IO.File.Move(Full(from),Full(target));}catch(IO.IOException){return false;}note("disk_move",from+">"+target);Look();return true;
    }
}
// Folders and files as in a file manager: menus, a list with double clicks, names that are edited in place, cut and paste, dragging.
sealed class PracticeFiles : Forms.Form {
    readonly PracticeDisk disk;readonly Func<string,string> text;readonly Forms.ListView list=new Forms.ListView();readonly Forms.TextBox address=new Forms.TextBox();string place="",cut;bool naming;
    public PracticeFiles(Func<string,string> text,Action<string,string> note){
        this.text=text;disk=new PracticeDisk(note,text);Text=text("pfiles.title");ClientSize=new Size(700,430);StartPosition=Forms.FormStartPosition.CenterScreen;
        list.Dock=Forms.DockStyle.Fill;list.View=Forms.View.Details;list.LabelEdit=true;list.MultiSelect=false;list.FullRowSelect=true;list.HideSelection=false;list.AllowDrop=true;list.Font=new Font("Segoe UI",11);
        list.Columns.Add(text("pfiles.name"),380);list.Columns.Add(text("pfiles.kind"),200);Controls.Add(list);
        address.Dock=Forms.DockStyle.Top;address.ReadOnly=true;address.AccessibleName=text("pfiles.address");Controls.Add(address);
        var menu=new Forms.MenuStrip();Controls.Add(menu);MainMenuStrip=menu;
        var file=new Forms.ToolStripMenuItem(text("pfiles.menu_file"));var fresh=new Forms.ToolStripMenuItem(text("pfiles.menu_new"));
        fresh.DropDownItems.Add(text("pfiles.new_folder"),null,delegate {NewFolder();});fresh.DropDownItems.Add(text("pfiles.new_text"),null,delegate {NewText();});
        file.DropDownItems.Add(fresh);file.DropDownItems.Add(text("pfiles.open"),null,delegate {OpenChosen();});
        var edit=new Forms.ToolStripMenuItem(text("pfiles.menu_edit"));Fill(edit.DropDownItems,true);menu.Items.Add(file);menu.Items.Add(edit);menu.Items.Add(text("pfiles.up"),null,delegate {place="";Fill();});
        var context=new Forms.ContextMenuStrip();context.Items.Add(text("pfiles.open"),null,delegate {OpenChosen();});Fill(context.Items,false);
        var more=new Forms.ToolStripMenuItem(text("pfiles.menu_new"));more.DropDownItems.Add(text("pfiles.new_folder"),null,delegate {NewFolder();});more.DropDownItems.Add(text("pfiles.new_text"),null,delegate {NewText();});context.Items.Add(more);list.ContextMenuStrip=context;
        list.DoubleClick+=delegate {OpenChosen();};
        list.KeyDown+=delegate(object s,Forms.KeyEventArgs e){if(e.KeyCode==Forms.Keys.Enter)OpenChosen();else if(e.KeyCode==Forms.Keys.F2)Rename();else if(e.KeyCode==Forms.Keys.Back){place="";Fill();}};
        list.AfterLabelEdit+=delegate(object s,Forms.LabelEditEventArgs e){
            naming=false;e.CancelEdit=true;if(e.Label==null)return;var item=list.Items[e.Item];var old=(string)item.Tag;var name=e.Label.Trim();
            if(!PracticeDisk.Valid(name) || String.Equals(name,item.Text,StringComparison.OrdinalIgnoreCase))return;
            if(disk.Folders.Contains(old)){
                if(!disk.Make(name))return;foreach(var inside in disk.Files.Keys.Where(k=>k.StartsWith(old+"\\",StringComparison.OrdinalIgnoreCase)).ToList())disk.Move(inside,name);disk.Drop(old);
            }else if(!disk.Move(old,Here(name)))return;
            BeginInvoke(new Action(delegate {Fill();Choose(name);}));
        };
        list.ItemDrag+=delegate(object s,Forms.ItemDragEventArgs e){list.DoDragDrop((string)((Forms.ListViewItem)e.Item).Tag,Forms.DragDropEffects.Move);};
        list.DragOver+=delegate(object s,Forms.DragEventArgs e){e.Effect=Under(e)!=null?Forms.DragDropEffects.Move:Forms.DragDropEffects.None;};
        list.DragDrop+=delegate(object s,Forms.DragEventArgs e){var folder=Under(e);if(folder!=null && disk.Move((string)e.Data.GetData(typeof(string)),folder))Fill();};
        list.BeforeLabelEdit+=delegate {naming=true;};
        var watch=new Forms.Timer {Interval=500};watch.Tick+=delegate {if(naming || !disk.Look())return;var chosen=list.SelectedItems.Count==0?null:list.SelectedItems[0].Text;if(place!="" && !disk.Folders.Contains(place))place="";Fill();if(chosen!=null)Choose(chosen);};watch.Start();
        FormClosed+=delegate {watch.Dispose();disk.Remove();};
        Fill();ActiveControl=list;
    }
    void Fill(Forms.ToolStripItemCollection items,bool keys){
        Action<string,Forms.Keys,Action> add=delegate(string key,Forms.Keys press,Action act){var item=new Forms.ToolStripMenuItem(text(key),null,delegate {act();});if(keys)item.ShortcutKeys=press;items.Add(item);};
        add("pfiles.cut",Forms.Keys.Control|Forms.Keys.X,delegate {cut=Chosen();});
        add("pfiles.paste",Forms.Keys.Control|Forms.Keys.V,delegate {if(cut!=null && disk.Move(cut,place)){cut=null;Fill();}});
        add("pfiles.rename",Forms.Keys.Control|Forms.Keys.R,Rename);
    }
    string Under(Forms.DragEventArgs e){var p=list.PointToClient(new Point(e.X,e.Y));var item=list.GetItemAt(p.X,p.Y);return item!=null && disk.Folders.Contains((string)item.Tag)?(string)item.Tag:null;}
    string Here(string name){return place==""?name:place+"\\"+name;}
    string Chosen(){return list.SelectedItems.Count==0?null:(string)list.SelectedItems[0].Tag;}
    void Choose(string name){foreach(Forms.ListViewItem item in list.Items)if(String.Equals(item.Text,name,StringComparison.OrdinalIgnoreCase)){item.Selected=true;item.Focused=true;}}
    void Rename(){if(list.SelectedItems.Count>0){list.Focus();list.SelectedItems[0].BeginEdit();}}
    void Fill(){
        address.Text=disk.Root+(place==""?"":"\\"+place);list.Items.Clear();
        if(place=="")foreach(var name in disk.Folders)list.Items.Add(new Forms.ListViewItem(new[]{name,text("pfiles.folder")}){Tag=name});
        foreach(var path in disk.Files.Keys){int cutAt=path.LastIndexOf('\\');if((cutAt<0?"":path.Substring(0,cutAt)).Equals(place,StringComparison.OrdinalIgnoreCase))list.Items.Add(new Forms.ListViewItem(new[]{path.Substring(cutAt+1),text("pfiles.text")}){Tag=path});}
    }
    string Free(string name,string end){var result=name+end;for(int i=2;disk.Files.ContainsKey(Here(result)) || disk.Folders.Contains(result);i++)result=name+" ("+i+")"+end;return result;}
    void NewFolder(){if(place!="")return;var name=Free(text("pfiles.new_folder"),"");if(disk.Make(name)){Fill();Choose(name);Rename();}}
    void NewText(){var name=Free(text("pfiles.new_text"),".txt");disk.Write(Here(name),"");Fill();Choose(name);Rename();}
    void OpenChosen(){
        var path=Chosen();if(path==null)return;if(disk.Folders.Contains(path)){place=path;Fill();return;}
        // A window of its own, as in Windows: the files can lie in front of it again. It ends with the practice files.
        var editor=Tongues.Turned(new PracticeEditor(text,disk,path));FormClosed+=delegate {if(!editor.IsDisposed)editor.Dispose();};editor.Show();editor.Activate();
    }
}
// A plain text editor. It asks when changed text would be lost.
sealed class PracticeEditor : Forms.Form {
    public PracticeEditor(Func<string,string> text,PracticeDisk disk,string path){
        Text=path.Substring(path.LastIndexOf('\\')+1)+" - "+text("pfiles.editor");ClientSize=new Size(520,300);StartPosition=Forms.FormStartPosition.CenterScreen;
        var box=new Forms.TextBox {Multiline=true,Dock=Forms.DockStyle.Fill,Font=new Font("Consolas",12),Text=disk.Files[path],AccessibleName=text("pfiles.editor")};Controls.Add(box);bool changed=false;box.TextChanged+=delegate {changed=true;};
        var menu=new Forms.MenuStrip();Controls.Add(menu);MainMenuStrip=menu;var file=new Forms.ToolStripMenuItem(text("pfiles.menu_file"));menu.Items.Add(file);
        Action save=delegate {disk.Write(path,box.Text);changed=false;};
        file.DropDownItems.Add(new Forms.ToolStripMenuItem(text("pfiles.save"),null,delegate {save();},Forms.Keys.Control|Forms.Keys.S));file.DropDownItems.Add(text("pfiles.close"),null,delegate {Close();});ActiveControl=box;
        FormClosing+=delegate(object s,Forms.FormClosingEventArgs e){
            if(!changed)return;var answer=AskBox.Practice(this,text("pfiles.question"),text("pfiles.editor"),Forms.MessageBoxButtons.YesNoCancel);
            if(answer==Forms.DialogResult.Cancel)e.Cancel=true;else if(answer==Forms.DialogResult.Yes)save();
        };
    }
}
// A command window that knows a few ordinary commands. It starts no program and connects to nothing.
sealed class PracticeCommand : Forms.Form {
    readonly string Prompt;readonly PracticeDisk disk;readonly Func<string,string> text;readonly Forms.TextBox box=new Forms.TextBox();int start;
    public PracticeCommand(Func<string,string> text,Action<string,string> note){
        this.text=text;disk=new PracticeDisk(note,text);Prompt=disk.Root+">";FormClosed+=delegate {disk.Remove();};Text=text("command.title");ClientSize=new Size(760,400);StartPosition=Forms.FormStartPosition.CenterScreen;
        box.Multiline=true;box.Dock=Forms.DockStyle.Fill;box.BackColor=Color.Black;box.ForeColor=Color.Gainsboro;box.Font=new Font("Consolas",12);box.ScrollBars=Forms.ScrollBars.Vertical;box.AccessibleName=text("command.title");Controls.Add(box);ActiveControl=box;
        box.Text=text("command.hello")+"\r\n\r\n"+Prompt;Shown+=delegate {End();};End();
        box.KeyDown+=delegate(object s,Forms.KeyEventArgs e){
            if(box.SelectionStart<start && !e.Control)box.SelectionStart=box.TextLength;
            if(e.KeyCode==Forms.Keys.Back && box.SelectionStart<=start && box.SelectionLength==0){e.SuppressKeyPress=true;return;}
            if(e.KeyCode!=Forms.Keys.Enter)return;e.SuppressKeyPress=true;
            foreach(var line in box.Text.Substring(Math.Min(start,box.TextLength)).Split(new[]{"\r\n","\n"},StringSplitOptions.RemoveEmptyEntries)){note("command",line.Trim());var said=Run(line.Trim());box.AppendText("\r\n"+(said==""?"":said+"\r\n")+"\r\n"+Prompt);}
            if(!box.Text.EndsWith(Prompt))box.AppendText("\r\n"+Prompt);End();
        };
    }
    void End(){start=box.TextLength;box.SelectionStart=start;box.SelectionLength=0;box.ScrollToCaret();}
    string Clean(string name){name=name.Trim().Trim('"');return name.StartsWith(disk.Root+"\\",StringComparison.OrdinalIgnoreCase)?name.Substring(disk.Root.Length+1):name.StartsWith(".\\")?name.Substring(2):name;}
    string Run(string line){
        int space=line.IndexOf(' ');var word=(space<0?line:line.Substring(0,space)).ToLowerInvariant();var rest=space<0?"":line.Substring(space+1).Trim();disk.Look();
        if(word=="echo"){
            int at=rest.IndexOf('>');if(at<0)return rest;bool more=at+1<rest.Length && rest[at+1]=='>';var name=Clean(rest.Substring(at+(more?2:1)));if(!PracticeDisk.Valid(name))return text("command.no_path");
            string old;disk.Write(name,(more && disk.Files.TryGetValue(name,out old)?old+"\r\n":"")+rest.Substring(0,at).Trim());return "";
        }
        if(word=="type"){string found;return disk.Files.TryGetValue(Clean(rest),out found)?found:text("command.no_file");}
        if(word=="dir")return String.Join("\r\n",disk.Folders.Select(f=>"<DIR>  "+f).Concat(disk.Files.Keys.Select(f=>"       "+f)));
        if(word=="mkdir" || word=="md")return disk.Make(Clean(rest))?"":String.Format(text("command.exists"),rest);
        if(word=="move"){var parts=rest.Split(new[]{' '},2);return parts.Length==2 && disk.Move(Clean(parts[0]),Clean(parts[1]))?"        "+text("command.moved"):text("command.no_file");}
        if(word=="ssh")return rest=="-V"?"OpenSSH_for_Practice_7.3p1":text("command.no_connection");
        return String.Format(text("command.unknown"),word);
    }
}
