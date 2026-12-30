using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing;
using System.Web.Script.Serialization;

class Entry { public string Name,Dir,Kind;public long Size,Offset;public int Link,Index; }
class Package {public string Name,Path;}
class Archive {
 public static string IOPath(string path){string full=System.IO.Path.GetFullPath(path);if(full.StartsWith(@"\\?\"))return full;return full.StartsWith(@"\\")?@"\\?\UNC\"+full.Substring(2):@"\\?\"+full;}
 public string File;public long Data,RawSize;public List<Entry> Entries=new List<Entry>();public List<int[]> Links=new List<int[]>();
 public static Dictionary<string,string> Types=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
 {"4c76c1757cdc38a2","attr_pc"},{"e04a4fb7dc14d678","bmat"},{"cb9a6c17fc68826f","dcm"},{"7383a34db2b0f14f","dds"},{"4e2f41194b1ac8f0","flowdistance"},{"e9445f12a6de7211","gfx"},{"de09e46deb62c29d","hkt"},{"655e446364ab3df3","hkxx"},{"ae5da7d59cb60ff7","Layer"},{"550d5b421fd43b35","lua"},{"7ab41f676f7d0359","nav"},{"c4bd7fe5408c244d","O3d"},{"16bfc245e97d570d","object-manifest"},{"d982644e0181f0a6","ppk"},{"dfd357267ab59a57","PSystem"},{"4f7693b73ae22cb5","region"},{"a386d0db4b26d311","ssdecal"},{"6e37a057b6cf15de","tpage"},{"04d521e716e65d39","tfnt"},{"3c4667de3d8a5c99","wmem"},{"3128818b8c45e3e5","world"}};
 public static string Hex(byte[] b){return BitConverter.ToString(b).Replace("-","").ToLowerInvariant();}
 public static void Need(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
 static uint Count(BinaryReader r){uint n=r.ReadUInt32();Need(n<=1000000,"Unreasonable index count.");return n;}
 public static string Str(BinaryReader r,bool be=false){uint n=be?BE(r):r.ReadUInt32();Need(n<=1048576,"Unreasonable string length.");byte[] b=r.ReadBytes((int)n);Need(b.Length==n,"Truncated string.");return Encoding.UTF8.GetString(b).TrimEnd('\0');}
 public static uint BE(BinaryReader r){var b=r.ReadBytes(4);Need(b.Length==4,"Truncated integer.");return (uint)b[0]<<24|(uint)b[1]<<16|(uint)b[2]<<8|b[3];}
 public static Archive Open(string path){
  var a=new Archive{File=System.IO.Path.GetFullPath(path)};
  using(var f=System.IO.File.OpenRead(a.File))using(var r=new BinaryReader(f)){
   Need(Encoding.ASCII.GetString(r.ReadBytes(4))=="OBPK" && r.ReadByte()==0 && r.ReadUInt32()==10 && r.ReadUInt32()==0,"Expected OBPK version10.");
   uint total=Count(r);r.ReadUInt32();uint start=r.ReadUInt32(),length=r.ReadUInt32();a.RawSize=r.ReadUInt32();
   long end=(long)start+length;Need(start>=49 && end+4<=f.Length,"Invalid index bounds.");f.Position=start;
   uint links=Count(r);for(int i=0;i<links;i++){uint n=Count(r);var ids=new int[n];for(int j=0;j<n;j++)ids[j]=r.ReadInt32();a.Links.Add(ids);}
   uint strings=Count(r);for(int i=0;i<strings;i++)Str(r);
   var kinds=new List<Tuple<string,uint>>();uint types=Count(r);long sum=0;
   for(int i=0;i<types;i++){byte[] hash=r.ReadBytes(8);Need(hash.Length==8,"Truncated type.");uint n=Count(r);kinds.Add(Tuple.Create(Hex(hash),n));sum+=n;}Need(sum==total,"Resource count mismatch.");
   long offset=0;foreach(var kind in kinds)for(int i=0;i<kind.Item2;i++){
    string name=Str(r),dir=Str(r);uint size=r.ReadUInt32();int link=r.ReadInt32();uint stored=r.ReadUInt32();r.ReadUInt32();r.ReadUInt32();int meta=r.ReadByte();Need(r.ReadBytes(meta).Length==meta,"Truncated resource metadata.");
    Need(stored==size,"Unsupported individually compressed resource.");Need(link==-1 || link>=0 && link<a.Links.Count,"Invalid package link.");
    a.Entries.Add(new Entry{Name=name,Dir=dir,Kind=kind.Item1,Size=size,Offset=offset,Link=link,Index=a.Entries.Count});offset+=size;
   }
   Need(f.Position<=end && offset==a.RawSize,"Resource sizes/index do not match.");while(f.Position<end)Need(r.ReadByte()==0,"Unexpected index padding.");Need(r.ReadUInt32()==a.RawSize,"Stream size mismatch.");a.Data=f.Position;
  }return a;
 }
 public static Dictionary<string,Package> Packages(string archive){
  var result=new Dictionary<string,Package>(StringComparer.OrdinalIgnoreCase);string folder=System.IO.Path.GetDirectoryName(archive),config=null;
  for(int i=0;i<6 && folder!=null;i++,folder=System.IO.Path.GetDirectoryName(folder))foreach(string rel in new[]{"config/packages.xml.bin","data/config/packages.xml.bin"}){string p=System.IO.Path.Combine(folder,rel);if(System.IO.File.Exists(p)){config=p;break;}}
  if(config==null)return result;
  using(var r=new BinaryReader(System.IO.File.OpenRead(config))){uint n=BE(r);Need(n<=1000000,"Unreasonable package count.");for(int i=0;i<n;i++){BE(r);r.ReadBytes(8);string name=Str(r,true);r.ReadBytes(8);string path=Str(r,true);uint id=BE(r);BE(r);var p=new Package{Name=name,Path=path};result[name]=p;result["#"+unchecked((int)id)]=p;}Need(r.BaseStream.Position==r.BaseStream.Length,"Trailing package database data.");}return result;
 }
 public List<string> Relative(Entry e,Dictionary<string,Package> packages){
  var paths=new List<Package>();Package p;if(e.Link>=0){foreach(int id in Links[e.Link]){if(id==-1)continue;if(packages.TryGetValue("#"+id,out p))paths.Add(p);else paths.Add(new Package{Path="by-archive/"+System.IO.Path.GetFileNameWithoutExtension(File),Name="unresolved-package-"+unchecked((uint)id)});}}
  else if(packages.TryGetValue(System.IO.Path.GetFileNameWithoutExtension(File),out p))paths.Add(p);
  else paths.Add(new Package{Path="by-archive",Name=System.IO.Path.GetFileNameWithoutExtension(File)});
  if(paths.Count==0)paths.Add(new Package{Path="by-archive",Name=System.IO.Path.GetFileNameWithoutExtension(File)});
  string extension; if(!Types.TryGetValue(e.Kind,out extension))extension="type_"+e.Kind;
  return paths.Select(x=>string.Join("/",(x.Path+"/"+x.Name+"/"+e.Dir.Trim('\\','/')+"/"+e.Name+"."+extension).Replace('\\','/').Split(new[]{'/'},StringSplitOptions.RemoveEmptyEntries))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
 }
}
class Limited : Stream {
 Stream inner;long remaining;public Limited(Stream s,long n){inner=s;remaining=n;}
 public override int Read(byte[] b,int o,int n){n=(int)Math.Min(n,remaining);int k=inner.Read(b,o,n);remaining-=k;return k;}
 public override bool CanRead{get{return true;}}public override bool CanSeek{get{return false;}}public override bool CanWrite{get{return false;}}public override long Length{get{throw new NotSupportedException();}}public override long Position{get{throw new NotSupportedException();}set{throw new NotSupportedException();}}public override void Flush(){}public override long Seek(long o,SeekOrigin s){throw new NotSupportedException();}public override void SetLength(long n){throw new NotSupportedException();}public override void Write(byte[] b,int o,int n){throw new NotSupportedException();}
}
class Extractor {
 public static void Zlib(FileStream input,long start,long length,Stream output,CancellationToken cancel,long maximum){
  Archive.Need(length>=6 && start+length<=input.Length,"Truncated zlib stream.");input.Position=start;int cmf=input.ReadByte(),flg=input.ReadByte();Archive.Need((cmf&15)==8 && (cmf>>4)<=7 && ((cmf<<8)+flg)%31==0 && (flg&32)==0,"Invalid zlib header.");
  uint s1=1,s2=0;long produced=0;var buf=new byte[65536];
  using(var deflate=new DeflateStream(new Limited(input,length-6),CompressionMode.Decompress)){
   int n;while((n=deflate.Read(buf,0,buf.Length))!=0){cancel.ThrowIfCancellationRequested();produced+=n;Archive.Need(produced<=maximum,"Decompression exceeded expected size.");output.Write(buf,0,n);for(int offset=0;offset<n;){int end=Math.Min(n,offset+5552);for(;offset<end;offset++){s1+=buf[offset];s2+=s1;}s1%=65521;s2%=65521;}}
  }
  input.Position=start+length-4;uint adler=0;for(int i=0;i<4;i++)adler=(adler<<8)|(uint)input.ReadByte();Archive.Need(adler==((s2<<16)|s1),"Zlib checksum mismatch.");input.Position=start+length;
 }
 public static string Decode(Archive a,FileStream raw,CancellationToken cancel){
  using(var input=System.IO.File.OpenRead(a.File)){
   input.Position=a.Data;int x=input.ReadByte(),y=input.ReadByte();bool flat=x>=0 && y>=0 && (x&15)==8 && ((x<<8)+y)%31==0;
   if(flat){try{Zlib(input,a.Data,input.Length-a.Data,raw,cancel,a.RawSize);Archive.Need(raw.Length==a.RawSize,"Raw size mismatch.");raw.Position=0;return "Anniversary / flat zlib";}catch(InvalidDataException){raw.SetLength(0);raw.Position=0;}}
   input.Position=a.Data;int blocks=0;using(var r=new BinaryReader(input,Encoding.UTF8,true)){
    while(input.Position<input.Length){cancel.ThrowIfCancellationRequested();Archive.Need(input.Length-input.Position>=4,"Truncated chunk header.");uint n=r.ReadUInt32();Archive.Need(n>=6 && n<=input.Length-input.Position,"Invalid chunk size.");long before=raw.Length;Zlib(input,input.Position,n,raw,cancel,Math.Min(1048576,a.RawSize-before));Archive.Need(raw.Length>before,"Empty compressed chunk.");blocks++;}
   }Archive.Need(raw.Length==a.RawSize,"Chunked stream size mismatch.");raw.Position=0;return "Master Crafted / "+blocks+" zlib chunks";
  }
 }
 public static string Safe(string root,string relative){
  var segments=relative.Replace('\\','/').Split(new[]{'/'},StringSplitOptions.RemoveEmptyEntries);Archive.Need(segments.Length>0 && segments.All(x=>x!=".." && x!="." && x.IndexOfAny(System.IO.Path.GetInvalidFileNameChars())<0),"Unsafe archive path.");
  string full=System.IO.Path.GetFullPath(System.IO.Path.Combine(root,System.IO.Path.Combine(segments)));string prefix=System.IO.Path.GetFullPath(root).TrimEnd('\\')+"\\";Archive.Need(full.StartsWith(prefix,StringComparison.OrdinalIgnoreCase),"Archive path escapes output folder.");
  string d=System.IO.Path.GetDirectoryName(full);while(d!=null && d.Length>=prefix.Length-1){if(Directory.Exists(Archive.IOPath(d)))Archive.Need((System.IO.File.GetAttributes(Archive.IOPath(d))&FileAttributes.ReparsePoint)==0,"Output contains a junction/symlink.");d=System.IO.Path.GetDirectoryName(d);}return full;
 }
 public static object Extract(string file,string destination,HashSet<int> selected,bool overwrite,CancellationToken cancel,Action<string> log){
  var a=Archive.Open(file);var db=Archive.Packages(a.File);var chosen=a.Entries.Where(e=>selected==null || selected.Contains(e.Index)).ToArray();
  // Validate all requested paths before creating any output.
  var targets=chosen.ToDictionary(e=>e,e=>a.Relative(e,db).Select(p=>Safe(destination,p)).ToArray());
  var sourceRoot=System.IO.Path.GetDirectoryName(a.File)+"\\";foreach(var t in targets.Values.SelectMany(x=>x))Archive.Need(!t.StartsWith(sourceRoot,StringComparison.OrdinalIgnoreCase),"Choose output outside the source package folder.");
  string temp=System.IO.Path.GetTempFileName();int written=0,skipped=0;
  try{using(var raw=new FileStream(temp,FileMode.Open,FileAccess.ReadWrite,FileShare.None,65536,FileOptions.DeleteOnClose)){
   log("Reading "+System.IO.Path.GetFileName(file)+"…");
   string format=Decode(a,raw,cancel);log(System.IO.Path.GetFileName(file)+": "+format+", "+chosen.Length+" selected resources");
   byte[] buffer=new byte[65536];foreach(var e in chosen)foreach(string target in targets[e]){
    cancel.ThrowIfCancellationRequested();string targetIO=Archive.IOPath(target);if(System.IO.File.Exists(targetIO) && !overwrite){skipped++;continue;}
    Directory.CreateDirectory(Archive.IOPath(System.IO.Path.GetDirectoryName(target)));string partial=Archive.IOPath(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(target),".smoppc-"+Guid.NewGuid().ToString("N")+".tmp"));
    try{using(var output=new FileStream(partial,FileMode.CreateNew,FileAccess.Write,FileShare.None)){raw.Position=e.Offset;long left=e.Size;while(left>0){cancel.ThrowIfCancellationRequested();int n=raw.Read(buffer,0,(int)Math.Min(buffer.Length,left));Archive.Need(n>0,"Truncated resource.");output.Write(buffer,0,n);left-=n;}}
     if(System.IO.File.Exists(targetIO))System.IO.File.Replace(partial,targetIO,null);else System.IO.File.Move(partial,targetIO);written++;
    }finally{if(System.IO.File.Exists(partial))System.IO.File.Delete(partial);}
   }log("Written: "+written+"; skipped existing: "+skipped);return new{archive=a.File,format=format,resources=chosen.Length,written=written,skippedExisting=skipped,mappedPaths=db.Count>0};
  }}finally{if(System.IO.File.Exists(temp))System.IO.File.Delete(temp);}
 }
}
class Window : Form {
 TextBox source=new TextBox(),dest=new TextBox();ArchiveCheckList archives=new ArchiveCheckList();ListView entries=new ListView();TextBox log=new TextBox();CheckBox individual=new CheckBox{Text="Extract selected files from the inspected archive only",AutoSize=true},overwrite=new CheckBox{Text="Overwrite existing files",AutoSize=true};ProgressBar progress=new ProgressBar();Button run=new Button{Text="Extract",Width=110},cancel=new Button{Text="Cancel",Enabled=false,Width=90};CancellationTokenSource stop;bool busy,updating;string inspected;
 public Window(){Text="Space Marine 1 - SMOPPC Reforged - Anniversary & Master Crafted Edition";Width=1160;Height=790;MinimumSize=new Size(900,640);Font=new Font("Segoe UI",9);StartPosition=FormStartPosition.CenterScreen;AllowDrop=true;
  var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=7,Padding=new Padding(12)};layout.RowStyles.Add(new RowStyle(SizeType.Absolute,38));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,38));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,36));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,35));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,120));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,38));Controls.Add(layout);
  source.Dock=DockStyle.Fill;dest.Dock=DockStyle.Fill;layout.Controls.Add(PathRow("Archives folder",source,"Browse…",BrowseSource));layout.Controls.Add(PathRow("Output folder",dest,"Browse…",BrowseDest));
  var toolbar=new FlowLayoutPanel{Dock=DockStyle.Fill};toolbar.Controls.Add(Btn("Add archives…",Add));toolbar.Controls.Add(Btn("Select all",()=>CheckArchives(true)));toolbar.Controls.Add(Btn("Select none",()=>CheckArchives(false)));toolbar.Controls.Add(Btn("Check for updates",CheckUpdates));toolbar.Controls.Add(Btn("Releases",Updates.OpenReleases));toolbar.Controls.Add(Btn("About / Credits",()=>MessageBox.Show(this,"Space Marine 1 - SMOPPC Reforged "+Updates.VersionText+"\n\nCredits to Santos and Cope for the original SMOPPC and their pioneering Space Marine modding tools and format research.\n\nIndependent C# implementation by ForgesOfTheImperium. Supports Anniversary & Master Crafted Edition.","About SMOPPC Reforged")));layout.Controls.Add(toolbar);
  var split=new SplitContainer{Dock=DockStyle.Fill,FixedPanel=FixedPanel.Panel1};archives.Dock=DockStyle.Fill;archives.FormattingEnabled=true;archives.Format+=(s,e)=>e.Value=System.IO.Path.GetFileName((string)e.ListItem);archives.HorizontalScrollbar=true;archives.CheckOnClick=true;split.Panel1.Controls.Add(archives);entries.Dock=DockStyle.Fill;entries.CheckBoxes=true;entries.View=View.Details;entries.FullRowSelect=true;entries.Columns.Add("File",470);entries.Columns.Add("Bytes",100);split.Panel2.Controls.Add(entries);layout.Controls.Add(split);Shown+=(s,e)=>split.SplitterDistance=450;
  var options=new FlowLayoutPanel{Dock=DockStyle.Fill};options.Controls.Add(individual);options.Controls.Add(Btn("All files",()=>CheckFiles(true)));options.Controls.Add(Btn("No files",()=>CheckFiles(false)));options.Controls.Add(overwrite);layout.Controls.Add(options);
  log.Dock=DockStyle.Fill;log.Multiline=true;log.ReadOnly=true;log.ScrollBars=ScrollBars.Vertical;layout.Controls.Add(log);var bottom=new FlowLayoutPanel{Dock=DockStyle.Fill};progress.Width=600;progress.Height=25;bottom.Controls.Add(progress);bottom.Controls.Add(run);bottom.Controls.Add(cancel);layout.Controls.Add(bottom);
  archives.SelectedIndexChanged+=(s,e)=>Inspect();run.Click+=(s,e)=>StartExtract();cancel.Click+=(s,e)=>{if(stop!=null)stop.Cancel();};FormClosing+=(s,e)=>{if(busy){e.Cancel=true;if(stop!=null)stop.Cancel();Write("Cancelling; close again after the current operation stops.");}};
  DragEnter+=(s,e)=>{if(!busy && e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};DragDrop+=(s,e)=>{foreach(string p in (string[])e.Data.GetData(DataFormats.FileDrop)){if(Directory.Exists(p))LoadFolder(p);else AddFile(p);}};
 }
 async void CheckUpdates(){if(busy || updating)return;updating=true;run.Enabled=false;try{await Updates.Check(this);}finally{updating=false;if(!IsDisposed)run.Enabled=true;}}
 Control PathRow(string label,TextBox text,string button,Action action){var row=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3};row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,110));row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,90));row.Controls.Add(new Label{Text=label,AutoSize=true,Padding=new Padding(0,7,0,0)});row.Controls.Add(text);row.Controls.Add(Btn(button,action));return row;}
 Button Btn(string text,Action a){var b=new Button{Text=text,AutoSize=true};b.Click+=(s,e)=>{if(!busy)a();};return b;}
 void Write(string s){if(InvokeRequired){BeginInvoke(new Action<string>(Write),s);return;}log.AppendText(s+Environment.NewLine);}
 void BrowseSource(){using(var d=new FolderBrowserDialog{Description="Choose the game folder or its data/packages folder"})if(d.ShowDialog()==DialogResult.OK)LoadFolder(d.SelectedPath);}
 void BrowseDest(){using(var d=new FolderBrowserDialog{Description="Choose where extracted files should be written"})if(d.ShowDialog()==DialogResult.OK)dest.Text=d.SelectedPath;}
 public void LoadFolder(string folder){if(busy)return;string p=Directory.Exists(System.IO.Path.Combine(folder,"data/packages"))?System.IO.Path.Combine(folder,"data"):folder;source.Text=p;archives.Items.Clear();foreach(string f in Directory.GetFiles(p,"*.oppc",SearchOption.AllDirectories).OrderBy(x=>x))AddFile(f);Write(archives.Items.Count+" archives found. Choose an output folder, then Extract. Existing files are skipped by default.");}
 void Add(){using(var d=new OpenFileDialog{Filter="Space Marine archives|*.oppc",Multiselect=true})if(d.ShowDialog()==DialogResult.OK)foreach(string f in d.FileNames)AddFile(f);}
 void AddFile(string f){if(System.IO.Path.GetExtension(f).Equals(".oppc",StringComparison.OrdinalIgnoreCase) && !archives.Items.Contains(f))archives.Items.Add(System.IO.Path.GetFullPath(f),true);}
 public void LoadInput(string p){if(Directory.Exists(p))LoadFolder(p);else if(System.IO.File.Exists(p))AddFile(p);}
 void CheckArchives(bool value){individual.Checked=false;for(int i=0;i<archives.Items.Count;i++)archives.SetItemChecked(i,value);}
 void CheckFiles(bool value){individual.Checked=true;foreach(ListViewItem item in entries.Items)item.Checked=value;}
 void Inspect(){if(busy || archives.SelectedItem==null)return;try{var a=Archive.Open((string)archives.SelectedItem);var db=Archive.Packages(a.File);entries.BeginUpdate();entries.Items.Clear();foreach(var e in a.Entries){var item=new ListViewItem(string.Join(" | ",a.Relative(e,db).ToArray())){Checked=true,Tag=e.Index};item.SubItems.Add(e.Size.ToString("N0"));entries.Items.Add(item);}entries.EndUpdate();inspected=a.File;}catch(Exception e){entries.EndUpdate();Write("Inspect error: "+e.Message);}}
 void StartExtract(){if(busy || updating)return;string output;try{output=System.IO.Path.GetFullPath(dest.Text);if(string.IsNullOrWhiteSpace(dest.Text))throw new Exception("Choose an output folder first.");}catch(Exception e){MessageBox.Show(e.Message);return;}
  string[] files=individual.Checked?(inspected==null?new string[0]:new[]{inspected}):archives.CheckedItems.Cast<string>().ToArray();var selected=individual.Checked?new HashSet<int>(entries.CheckedItems.Cast<ListViewItem>().Select(x=>(int)x.Tag)):null;
  if(files.Length==0 || selected!=null && selected.Count==0){MessageBox.Show("Select archives or files to extract.");return;}bool replace=overwrite.Checked;busy=true;stop=new CancellationTokenSource();run.Enabled=false;cancel.Enabled=true;archives.Enabled=false;entries.Enabled=false;source.Enabled=false;dest.Enabled=false;progress.Maximum=files.Length;progress.Value=0;
  Task.Factory.StartNew(()=>{var reports=new List<object>();int errors=0;bool cancelled=false;try{Directory.CreateDirectory(output);for(int i=0;i<files.Length;i++){try{reports.Add(Extractor.Extract(files[i],output,selected,replace,stop.Token,Write));}catch(OperationCanceledException){cancelled=true;break;}catch(Exception e){errors++;Write("ERROR "+System.IO.Path.GetFileName(files[i])+": "+e.Message);}int n=i+1;BeginInvoke(new Action(()=>progress.Value=n));}string report=System.IO.Path.Combine(output,"smoppc-report-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".json");System.IO.File.WriteAllText(report,new JavaScriptSerializer{MaxJsonLength=int.MaxValue}.Serialize(new{cancelled=cancelled,errors=errors,archives=reports}));Write((cancelled?"Cancelled.":"Finished.")+" Archive errors: "+errors+". Report: "+report);}catch(Exception e){Write("ERROR: "+e.Message);}finally{BeginInvoke(new Action(()=>{busy=false;run.Enabled=true;cancel.Enabled=false;archives.Enabled=true;entries.Enabled=true;source.Enabled=true;dest.Enabled=true;stop.Dispose();stop=null;}));}});
 }
 public void Smoke(string folder,string png){LoadFolder(folder);if(archives.Items.Count>0){archives.SelectedIndex=0;CheckArchives(false);if(archives.CheckedItems.Count!=0)throw new Exception("Select none failed");CheckArchives(true);if(archives.CheckedItems.Count!=archives.Items.Count)throw new Exception("Select all failed");}Show();Application.DoEvents();using(var bitmap=new Bitmap(Width,Height)){DrawToBitmap(bitmap,new Rectangle(0,0,Width,Height));bitmap.Save(png);}Close();}
 public void BatchSmoke(string folder,string output){LoadFolder(folder);dest.Text=output;Show();Application.DoEvents();StartExtract();WaitSmoke();if(log.Text.Contains("ERROR"))throw new Exception(log.Text);Console.WriteLine("PASS GUI background batch extraction");archives.SelectedIndex=0;CheckFiles(false);for(int i=0;i<Math.Min(2,entries.Items.Count);i++)entries.Items[i].Checked=true;dest.Text=output+"-selected";StartExtract();WaitSmoke();if(log.Text.Contains("ERROR"))throw new Exception(log.Text);Console.WriteLine("PASS GUI individual-file extraction");Close();}
 void WaitSmoke(){var timer=System.Diagnostics.Stopwatch.StartNew();while(busy){Application.DoEvents();Thread.Sleep(10);if(timer.ElapsedMilliseconds>60000){stop.Cancel();throw new Exception("GUI smoke timed out");}}}
}
static class Program {
 [STAThread]static int Main(string[] args){try{
  if(args.Length==3 && args[0]=="--cleanup-update"){UpdateInstaller.Cleanup(args[1],int.Parse(args[2]));args=new string[0];}
  if(args.Length==4 && args[0]=="--apply-update")return UpdateInstaller.Run(int.Parse(args[1]),args[2],args[3]);
  if(args.Length==1 && args[0]=="--version"){Console.WriteLine(Updates.VersionText);return 0;}
  if(args.Length>0 && args[0]=="--extract"){if(args.Length<3)throw new Exception("Usage: --extract archive.oppc output-folder [--overwrite] [--indices 0,2]");int i=Array.IndexOf(args,"--indices");HashSet<int> selected=i<0?null:new HashSet<int>(args[i+1].Split(',').Select(int.Parse));var r=Extractor.Extract(args[1],args[2],selected,args.Contains("--overwrite"),CancellationToken.None,Console.WriteLine);Console.WriteLine(new JavaScriptSerializer().Serialize(r));return 0;}
  if(args.Length==2 && args[0]=="--scan"){int count=0;foreach(string file in Directory.GetFiles(args[1],"*.oppc",SearchOption.AllDirectories)){var a=Archive.Open(file);var db=Archive.Packages(file);foreach(var e in a.Entries)foreach(string relative in a.Relative(e,db))Extractor.Safe(System.IO.Path.Combine(System.IO.Path.GetTempPath(),"smoppc-path-check"),relative);count++;}Console.WriteLine("Validated indices and output paths for "+count+" archives.");return 0;}
  if(args.Length>0 && args[0]=="--verify"){int bad=0;foreach(string file in args.Skip(1)){string temp=System.IO.Path.GetTempFileName();try{var a=Archive.Open(file);using(var f=new FileStream(temp,FileMode.Open,FileAccess.ReadWrite,FileShare.None,65536,FileOptions.DeleteOnClose))Console.WriteLine(file+": "+Extractor.Decode(a,f,CancellationToken.None)+"; "+a.Entries.Count+" resources verified");}catch(Exception e){bad++;Console.WriteLine("ERROR "+file+": "+e.Message);}finally{if(System.IO.File.Exists(temp))System.IO.File.Delete(temp);}}return bad==0?0:1;}
  Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);var window=new Window();if(args.Length==3 && args[0]=="--gui-smoke"){window.Smoke(args[1],args[2]);return 0;}if(args.Length==3 && args[0]=="--gui-batch-smoke"){window.BatchSmoke(args[1],args[2]);return 0;}foreach(string input in args)window.LoadInput(input);Application.Run(window);return 0;
 }catch(Exception e){Console.Error.WriteLine(e.Message);if(args.Length==0)MessageBox.Show(e.Message,"SMOPPC Reforged");return 1;}}
}
