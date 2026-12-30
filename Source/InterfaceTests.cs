using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Linq;
using System.Windows.Forms;
using System.Runtime.InteropServices;

class InterfaceTests {
 [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr handle,int msg,IntPtr w,IntPtr l);
 static void Assert(bool value,string message){if(!value)throw new Exception(message);}
 static void Click(ArchiveCheckList list,int x,bool twice){int y=list.GetItemRectangle(0).Top+5;var pos=(IntPtr)((y<<16)|x);SendMessage(list.Handle,twice?0x203:0x201,(IntPtr)1,pos);SendMessage(list.Handle,0x202,IntPtr.Zero,pos);Application.DoEvents();}
 static byte[] Zip(bool unsafeName){using(var bytes=new MemoryStream()){using(var zip=new ZipArchive(bytes,ZipArchiveMode.Create,true)){foreach(string name in UpdateInstaller.Files){var entry=zip.CreateEntry(unsafeName && name=="LICENSE"?"../LICENSE":name);using(var output=new StreamWriter(entry.Open()))output.Write("new "+name);}}return bytes.ToArray();}}
 [STAThread]static int Main(){string temp=Path.Combine(Path.GetTempPath(),"smoppc-interface-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temp);try{
  Application.EnableVisualStyles();using(var form=new Form())using(var list=new ArchiveCheckList{Dock=DockStyle.Fill,CheckOnClick=true}){form.Controls.Add(list);list.Items.Add("archive.oppc",false);form.Show();Application.DoEvents();Click(list,90,false);Assert(!list.GetItemChecked(0) && list.SelectedIndex==0,"Row click changed check state");Click(list,90,false);Click(list,90,true);Assert(!list.GetItemChecked(0),"Repeated row click toggled checkbox");Click(list,6,false);Assert(list.GetItemChecked(0),"Checkbox did not enable item");Click(list,90,false);Assert(list.GetItemChecked(0),"Row click cleared item");Click(list,6,false);Assert(!list.GetItemChecked(0),"Checkbox did not disable item");form.Close();}Console.WriteLine("PASS checkbox hit testing: row, repeat, double click, checkbox on/off");
  Assert(Updates.ParseVersion("v1.2.0")>Updates.ParseVersion("1.1.0"),"Version comparison failed");Assert(Updates.Matches(Encoding.UTF8.GetBytes("abc"),"sha256:ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"),"Digest rejected");Assert(!Updates.Matches(new byte[]{0},"sha256:bad"),"Bad digest accepted");Console.WriteLine("PASS release version and SHA-256 validation");
  string stage=Path.Combine(temp,"stage"),root=Path.Combine(temp,"installed");Directory.CreateDirectory(stage);Directory.CreateDirectory(root);UpdateInstaller.Stage(Zip(false),stage);foreach(string name in UpdateInstaller.Files)File.WriteAllText(Path.Combine(root,name),"old");UpdateInstaller.Install(stage,root);Assert(UpdateInstaller.Files.All(name=>File.ReadAllText(Path.Combine(root,name))=="new "+name),"Installation mismatch");Assert(!Directory.Exists(Path.Combine(stage,"previous")),"Backup retained");Console.WriteLine("PASS in-tool install replaces all files without old-version backups");
  string bad=Path.Combine(temp,"bad");Directory.CreateDirectory(bad);bool rejected=false;try{UpdateInstaller.Stage(Zip(true),bad);}catch(InvalidDataException){rejected=true;}Assert(rejected && Directory.GetFiles(bad).Length==0,"Unsafe ZIP not rejected before writes");Console.WriteLine("PASS unexpected/traversal ZIP rejected");
  using(var locked=new FileStream(Path.Combine(root,UpdateInstaller.Files[2]),FileMode.Open,FileAccess.Read,FileShare.None)){bool blocked=false;try{UpdateInstaller.Install(stage,root);}catch(IOException){blocked=true;}Assert(blocked,"Locked files not detected");}Console.WriteLine("PASS locked-file update preflight");return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}finally{Directory.Delete(temp,true);}}
}
