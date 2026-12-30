using System;using System.IO;using System.Linq;using System.Collections.Generic;using System.Threading;
class Tests {
 static void Assert(bool b,string message){if(!b)throw new Exception(message);}
 static int Main(string[] args){try{
  string root=Path.GetFullPath(args[0]),archive=args[1];Directory.CreateDirectory(root);
  foreach(string relative in new[]{"../escape","x/../../escape","x/C:/escape","x/evil:stream"}){bool rejected=false;try{Extractor.Safe(root,relative);}catch(InvalidDataException){rejected=true;}Assert(rejected,"Unsafe path accepted: "+relative);}Console.WriteLine("PASS traversal and alternate-stream paths rejected");
  var a=Archive.Open(archive);var db=Archive.Packages(archive);var entry=a.Entries.First(e=>e.Kind=="e04a4fb7dc14d678");var selected=new HashSet<int>{entry.Index};
  string longRoot=root;while(longRoot.Length<330)longRoot=Path.Combine(longRoot,"long-directory-segment-0123456789");
  Extractor.Extract(archive,longRoot,selected,false,CancellationToken.None,s=>{});string target=Extractor.Safe(longRoot,a.Relative(entry,db)[0]);Assert(new FileInfo(Archive.IOPath(target)).Length==entry.Size,"Long path output wrong");Console.WriteLine("PASS extraction beyond260characters");
  File.WriteAllText(Archive.IOPath(target),"sentinel");Extractor.Extract(archive,longRoot,selected,false,CancellationToken.None,s=>{});Assert(File.ReadAllText(Archive.IOPath(target))=="sentinel","Existing file overwritten without permission");Extractor.Extract(archive,longRoot,selected,true,CancellationToken.None,s=>{});Assert(new FileInfo(Archive.IOPath(target)).Length==entry.Size,"Explicit overwrite failed");Console.WriteLine("PASS skip-existing and explicit overwrite");
  bool cancelled=false;var token=new CancellationTokenSource();token.Cancel();try{Extractor.Extract(archive,Path.Combine(root,"cancelled"),selected,false,token.Token,s=>{});}catch(OperationCanceledException){cancelled=true;}Assert(cancelled && !Directory.Exists(Path.Combine(root,"cancelled")),"Cancellation left output");Console.WriteLine("PASS cancellation before write");
  string bad=Path.Combine(root,"bad-checksum.oppc");byte[] bytes=File.ReadAllBytes(archive);bytes[bytes.Length-1]^=1;File.WriteAllBytes(bad,bytes);bool corrupt=false;try{using(var raw=new FileStream(Path.Combine(root,"corrupt-raw.tmp"),FileMode.Create,FileAccess.ReadWrite,FileShare.None,65536,FileOptions.DeleteOnClose))Extractor.Decode(Archive.Open(bad),raw,CancellationToken.None);}catch(InvalidDataException){corrupt=true;}Assert(corrupt,"Bad checksum accepted");Console.WriteLine("PASS corrupt checksum rejected");return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
