using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Diagnostics;
using System.Windows.Forms;

static class UpdateInstaller {
 public static readonly string[] Files={"Space Marine 1 - SMOPPC Reforged.exe","Space Marine 1 - SMOPPC Reforged.exe.config","Space Marine 1 - SMOPPC Reforged CLI.exe","Space Marine 1 - SMOPPC Reforged CLI.exe.config","README.md","CREDITS.md","LICENSE"};
 public static string Quote(string text){if(text.Contains('"'))throw new InvalidDataException("Invalid quoted path.");return "\""+text.TrimEnd('\\')+"\"";}
 public static void Stage(byte[] bytes,string stage){
  using(var stream=new MemoryStream(bytes))using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
   if(zip.Entries.Count!=Files.Length || Files.Any(name=>zip.Entries.Count(e=>e.FullName==name)!=1))throw new InvalidDataException("Update ZIP has unexpected or missing files.");
   foreach(var entry in zip.Entries){if(entry.Length>50*1024*1024)throw new InvalidDataException("Update file is too large.");using(var input=entry.Open())using(var output=File.Create(Path.Combine(stage,entry.FullName)))input.CopyTo(output);}
  }
 }
 public static void Install(string stage,string root){
  foreach(string name in Files)if(!File.Exists(Path.Combine(stage,name)))throw new InvalidDataException("Incomplete staged update.");
  // Preflight all current files before replacing any. No old-version backups are retained.
  foreach(string name in Files){string path=Path.Combine(root,name);if(Directory.Exists(path))throw new IOException("A directory blocks the update: "+name);if(File.Exists(path))using(var check=new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){} }
  foreach(string name in Files){string target=Path.Combine(root,name);File.Copy(Path.Combine(stage,name),target,true);}
 }
 public static void Cleanup(string stage,int pid){
  string full=Path.GetFullPath(stage).TrimEnd(Path.DirectorySeparatorChar);
  string temp=Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar);
  string name=Path.GetFileName(full);Guid id;
  if(!string.Equals(Path.GetDirectoryName(full),temp,StringComparison.OrdinalIgnoreCase) || !name.StartsWith("SMOPPC-Reforged-Update-") || !Guid.TryParseExact(name.Substring("SMOPPC-Reforged-Update-".Length),"N",out id))return;
  System.Threading.Tasks.Task.Factory.StartNew(()=>{try{try{using(var helper=Process.GetProcessById(pid))if(!helper.WaitForExit(30000))return;}catch(ArgumentException){}Directory.Delete(full,true);}catch(IOException){}catch(UnauthorizedAccessException){}});
 }
 public static int Run(int pid,string root,string executable){
  string stage=AppDomain.CurrentDomain.BaseDirectory;
  try{
   if(!Files.Take(4).Contains(executable) || !executable.EndsWith(".exe"))throw new InvalidDataException("Unexpected application name.");
   try{using(var parent=Process.GetProcessById(pid)){string expected=Path.Combine(Path.GetFullPath(root),executable);if(!parent.MainModule.FileName.Equals(expected,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Update parent does not match installation.");if(!parent.WaitForExit(30000))throw new IOException("The application did not close. No update installed.");}}catch(ArgumentException){}
   Install(stage,root);
   Process.Start(new ProcessStartInfo(Path.Combine(root,executable)){UseShellExecute=true,WorkingDirectory=root,Arguments="--cleanup-update "+Quote(stage)+" "+Process.GetCurrentProcess().Id});return 0;
  }catch(Exception e){File.WriteAllText(Path.Combine(stage,"update-error.txt"),e.ToString());MessageBox.Show("Update failed: "+e.Message+"\n\nPlease retry the update or download a fresh release from GitHub.\nDetails: "+stage,"SMOPPC Reforged Update");return 1;}
 }
}
