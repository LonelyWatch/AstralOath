using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

if(args.Length!=5)throw new ArgumentException("BankSample <project root> <read-only bank> <sample name> <expected index> <artifact wav>");
string root=Path.GetFullPath(args[0]),bank=Path.GetFullPath(args[1]),wanted=args[2],output=Path.GetFullPath(args[4]);
int expected=int.Parse(args[3]);
if(!output.StartsWith(Path.Combine(root,".artifacts")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
    throw new InvalidDataException("Native capture output must stay inside project artifacts.");
var library=NativeLibrary.Load(Path.Combine(root,"Assets/ThirdParty/FMOD/Plugins/x86_64/fmodstudioL.dll"));
NativeLibrary.SetDllImportResolver(typeof(FMOD.System).Assembly,(name,_,_)=>name.StartsWith("fmod",StringComparison.Ordinal)?library:IntPtr.Zero);
byte[] bytes=File.ReadAllBytes(bank);
int fsb=bytes.AsSpan().IndexOf("FSB5"u8);
if(fsb<0||fsb>bytes.Length-60)throw new InvalidDataException("No complete FSB5 header.");
int count=BitConverter.ToInt32(bytes,fsb+8),headers=BitConverter.ToInt32(bytes,fsb+12),names=BitConverter.ToInt32(bytes,fsb+16),data=BitConverter.ToInt32(bytes,fsb+20);
int length=checked(60+headers+names+data),namesStart=checked(fsb+60+headers),namesEnd=checked(namesStart+names);
if(count<=0||count>100000||headers<0||names<count*4||data<=0||fsb+length>bytes.Length)
    throw new InvalidDataException("Invalid FSB5 bounds.");
int sampleIndex=-1;
for(int i=0;i<count;i++)
{
    int start=checked(namesStart+BitConverter.ToInt32(bytes,namesStart+i*4));
    if(start<namesStart+count*4||start>=namesEnd)throw new InvalidDataException("Invalid FSB5 name offset.");
    int end=Array.IndexOf(bytes,(byte)0,start,namesEnd-start);
    if(end<0)throw new InvalidDataException("Unterminated FSB5 name.");
    string name=new UTF8Encoding(false,true).GetString(bytes,start,end-start);
    if(name==wanted){if(sampleIndex>=0)throw new InvalidDataException("Ambiguous sample identity.");sampleIndex=i;}
}
if(sampleIndex!=expected)throw new InvalidDataException($"Source sample index differs: {sampleIndex} != {expected}.");
byte[] source=bytes.AsSpan(fsb,length).ToArray();
Check(FMOD.Factory.System_Create(out var system));
IntPtr outputName=Marshal.StringToCoTaskMemUTF8(output);
try
{
    Check(system.setOutput(FMOD.OUTPUTTYPE.WAVWRITER_NRT));
    Check(system.setSoftwareFormat(48000,FMOD.SPEAKERMODE.STEREO,0));
    Check(system.init(32,FMOD.INITFLAGS.NORMAL,outputName));
    var info=new FMOD.CREATESOUNDEXINFO{cbsize=Marshal.SizeOf<FMOD.CREATESOUNDEXINFO>(),length=(uint)source.Length};
    Check(system.createSound(source,FMOD.MODE.OPENMEMORY|FMOD.MODE.CREATESAMPLE,ref info,out var parent));
    try
    {
        Check(parent.getNumSubSounds(out int actualCount));
        if(actualCount!=count)throw new InvalidDataException("Native sample count differs from FSB5.");
        Check(parent.getSubSound(sampleIndex,out var sample));
        Check(sample.getName(out string nativeName,256));
        if(nativeName!=wanted)throw new InvalidDataException("Native decoder resolved another sample.");
        Check(sample.getLength(out uint duration,FMOD.TIMEUNIT.MS));
        if(duration==0||duration>180000)throw new InvalidDataException("Invalid native sample length.");
        Check(system.playSound(sample,default,false,out _));
        Check(system.getDSPBufferSize(out uint buffer,out _));
        for(int i=0;i<Math.Ceiling((duration+500d)*48/buffer);i++)Check(system.update());
        File.WriteAllText(output+".json",JsonSerializer.Serialize(new{sample=nativeName,index=sampleIndex,durationMs=duration,
            sourceBank=Path.GetFileName(bank),bankSha256=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()},new JsonSerializerOptions{WriteIndented=true}));
        Console.WriteLine($"{nativeName} index={sampleIndex} durationMs={duration}");
    }
    finally{parent.release();}
}
finally{system.release();Marshal.FreeCoTaskMem(outputName);}
static void Check(FMOD.RESULT result){if(result!=FMOD.RESULT.OK)throw new InvalidOperationException(result.ToString());}
