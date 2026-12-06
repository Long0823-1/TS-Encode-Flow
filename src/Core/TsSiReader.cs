using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace TsEncodeFlow {
 // EpgDataCap3.dll が無い環境（Linux等）向けに、TS内のSDT/EITから
 // 局情報・番組情報を直接読む。NativeEpg.Fill と同じ契約で Metadata を埋め、
 // 番組の選択は EpgSelection / EpgClock を共有する。
 public static class TsSiReader {
  sealed class ServiceInfo {public int Onid,Tsid,Sid,Type;public string Name="";}
  sealed class EventInfo {public int Onid,Tsid,Sid,Section;public EpgCandidate Candidate;}

  public static void Fill(string file,Metadata m,CancellationToken token,long middlePosition=-1,Action<string> log=null) {
   token.ThrowIfCancellationRequested();
   var clock=new EpgClock(m.PcrPid>=0?m.PcrPid:m.VideoPid);
   var services=new List<ServiceInfo>();
   var events=new List<EventInfo>();
   using var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read,1<<20);
   int stride=TransportStream.PacketSize(file);if(stride==0)stride=188;int header=TransportStream.HeaderOffset(stride);
   var assemblers=new Dictionary<int,SectionAssembler>{{0x11,new SectionAssembler()},{0x12,new SectionAssembler()}};
   void Scan(long position,long limit,bool anchor) {
    input.Position=Math.Clamp(position,0,input.Length);long read=0;byte[] raw=new byte[stride];byte[] packet=new byte[188];
    while(read<limit&&input.Read(raw,0,stride)==stride) {
     read+=stride;if(read%(stride*1024)==0)token.ThrowIfCancellationRequested();
     if(raw[header]!=0x47){input.Position-=stride-1;continue;}
     Array.Copy(raw,header,packet,0,188);
     if(anchor)clock.Add(packet);
     int pid=((packet[1]&31)<<8)|packet[2];
     if(!assemblers.TryGetValue(pid,out var assembler))continue;
     if((packet[1]&128)!=0||(packet[3]&192)!=0)continue;
     int control=(packet[3]>>4)&3;if(control!=1&&control!=3)continue;
     int at=control==3?5+packet[4]:4;if(at>=188)continue;
     foreach(var section in assembler.Feed(new ReadOnlySpan<byte>(packet,at,188-at),(packet[1]&64)!=0)) {
      if(pid==0x11)ParseSdt(section,services);else ParseEit(section,events);
     }
    }
   }
   Scan(0,64*1024*1024,true);
   ServiceInfo selected=null;
   foreach(var service in services) {
    if(m.ServiceId!=0&&service.Sid!=m.ServiceId||m.TransportId!=0&&service.Tsid!=m.TransportId)continue;
    if(selected==null||m.ServiceId==0&&selected.Type!=1&&service.Type==1)selected=service;
    if(m.ServiceId!=0)break;
   }
   if(selected==null)return;
   m.NetworkId=selected.Onid;m.TransportId=selected.Tsid;m.ServiceId=selected.Sid;
   if(!string.IsNullOrWhiteSpace(selected.Name))m.Channel=selected.Name;
   var candidates=new List<EpgCandidate>();
   EpgCandidate Collect(int fromIndex) {
    EpgCandidate present=null;
    for(int i=fromIndex;i<events.Count;i++) {
     var e=events[i];
     if(e.Sid!=selected.Sid||e.Tsid!=selected.Tsid||e.Onid!=selected.Onid)continue;
     if(!string.IsNullOrWhiteSpace(e.Candidate.Title))candidates.Add(e.Candidate);
     if(e.Section==0)present=e.Candidate;
    }
    return present;
   }
   var beginning=Collect(0);EpgCandidate middle=null;
   if(middlePosition>=0&&middlePosition<input.Length){int mark=events.Count;Scan(middlePosition,16*1024*1024,false);middle=Collect(mark);}
   // 同じ番組の重複（セクション再送・冒頭と中央の両方）を除く。
   candidates=candidates.GroupBy(c=>(c.EventId,c.Start)).Select(g=>g.First()).ToList();
   var chosen=EpgSelection.Choose(candidates,clock.RecordingStart,m.Duration,middle,beginning);
   if(chosen==null)return;
   m.Title=chosen.Title;m.Description=chosen.Description;m.EventId=chosen.EventId;if(chosen.Start!=default)m.Start=chosen.Start;
   m.Source=EpgSelection.Overlap(chosen,clock.RecordingStart,m.Duration)>0?"TS内のEIT/SDT（放送時計・録画範囲との重複時間で番組を選択）":!string.IsNullOrWhiteSpace(middle?.Title)?"TS内のEIT/SDT（重複時間を判定できないため録画中央の番組を選択）":"TS内のEIT/SDT（重複時間・録画中央を判定できないため冒頭の番組へフォールバック）";
   log?.Invoke("番組情報の選択："+m.Title+" / "+m.Source+(clock.RecordingStart.HasValue?" / 録画先頭の放送時刻 "+clock.RecordingStart.Value.ToString("yyyy/MM/dd HH:mm:ss"):""));
  }

  static void ParseSdt(byte[] s,List<ServiceInfo> services) {
   if(s.Length<15||s[0]!=0x42||(s[5]&1)==0||!CrcOk(s))return;
   int tsid=(s[3]<<8)|s[4],onid=(s[8]<<8)|s[9],end=s.Length-4;
   for(int i=11;i+5<=end;) {
    int sid=(s[i]<<8)|s[i+1],loop=((s[i+3]&15)<<8)|s[i+4],j=i+5,stop=Math.Min(j+loop,end);
    if(j+loop>end)break;
    while(j+2<=stop) {
     int tag=s[j],len=s[j+1];if(j+2+len>stop)break;
     if(tag==0x48&&len>=3) {
      int type=s[j+2],providerLen=s[j+3],nameAt=j+4+providerLen;
      if(nameAt< j+2+len) {
       int nameLen=s[nameAt];
       if(nameAt+1+nameLen<=j+2+len) {
        string name=AribText.Decode(new ReadOnlySpan<byte>(s,nameAt+1,nameLen));
        var existing=services.FirstOrDefault(x=>x.Sid==sid&&x.Tsid==tsid&&x.Onid==onid);
        if(existing==null)services.Add(new ServiceInfo {Onid=onid,Tsid=tsid,Sid=sid,Type=type,Name=name});
        else if(string.IsNullOrWhiteSpace(existing.Name))existing.Name=name;
       }
      }
     }
     j+=2+len;
    }
    i=stop;
   }
  }

  static void ParseEit(byte[] s,List<EventInfo> events) {
   if(s.Length<18||s[0]!=0x4E||(s[5]&1)==0||!CrcOk(s))return;
   int sid=(s[3]<<8)|s[4],section=s[6],tsid=(s[8]<<8)|s[9],onid=(s[10]<<8)|s[11],end=s.Length-4;
   for(int i=14;i+12<=end;) {
    int eventId=(s[i]<<8)|s[i+1];
    int mjd=(s[i+2]<<8)|s[i+3];
    int loop=((s[i+10]&15)<<8)|s[i+11],j=i+12,stop=Math.Min(j+loop,end);
    if(j+loop>end)break;
    var candidate=new EpgCandidate {EventId=eventId};
    int h=Bcd(s[i+4]),min=Bcd(s[i+5]),sec=Bcd(s[i+6]);
    if(mjd!=0xFFFF&&h>=0&&h<=23&&min>=0&&min<=59&&sec>=0&&sec<=59)
    candidate.Start=new DateTime(1858,11,17).AddDays(mjd).AddHours(h).AddMinutes(min).AddSeconds(sec);
    int dh=Bcd(s[i+7]),dm=Bcd(s[i+8]),ds=Bcd(s[i+9]);
    if(dh>=0&&dm>=0&&dm<=59&&ds>=0&&ds<=59)candidate.Duration=dh*3600+dm*60+ds;
    while(j+2<=stop) {
     int tag=s[j],len=s[j+1];if(j+2+len>stop)break;
     if(tag==0x4D&&len>=5) {
      int nameLen=s[j+5],nameAt=j+6;
      if(nameAt+nameLen<j+2+len) {
       int textLen=s[nameAt+nameLen],textAt=nameAt+nameLen+1;
       if(textAt+textLen<=j+2+len) {
        candidate.Title=AribText.Decode(new ReadOnlySpan<byte>(s,nameAt,nameLen));
        candidate.Description=AribText.Decode(new ReadOnlySpan<byte>(s,textAt,textLen));
       }
      }
     }
     j+=2+len;
    }
    events.Add(new EventInfo {Onid=onid,Tsid=tsid,Sid=sid,Section=section,Candidate=candidate});
    i=stop;
   }
  }

  static int Bcd(byte v)=>((v&15)>9||(v>>4)>9)?-1:(v>>4)*10+(v&15);

  static readonly uint[] CrcTable=BuildCrcTable();
  static uint[] BuildCrcTable() {
   var table=new uint[256];
   for(uint i=0;i<256;i++){uint c=i<<24;for(int k=0;k<8;k++)c=(c&0x80000000)!=0?(c<<1)^0x04C11DB7:c<<1;table[i]=c;}
   return table;
  }
  static bool CrcOk(byte[] s) {
   uint crc=0xFFFFFFFF;
   foreach(byte b in s)crc=(crc<<8)^CrcTable[((crc>>24)^b)&0xFF];
   return crc==0;
  }

  sealed class SectionAssembler {
   readonly List<byte> buffer=new();
   public IEnumerable<byte[]> Feed(ReadOnlySpan<byte> payload,bool pusi) {
    var done=new List<byte[]>();
    if(pusi) {
     int pointer=payload[0];
     if(pointer>0&&buffer.Count>0) {
      buffer.AddRange(payload.Slice(1,Math.Min(pointer,payload.Length-1)).ToArray());
      Extract(done);
     }
     buffer.Clear();
     if(1+pointer<payload.Length)buffer.AddRange(payload.Slice(1+pointer).ToArray());
    }else buffer.AddRange(payload.ToArray());
    Extract(done);
    return done;
   }
   void Extract(List<byte[]> done) {
    while(buffer.Count>=3) {
     if(buffer[0]==0xFF){buffer.Clear();return;}
     int length=3+((buffer[1]&15)<<8|buffer[2]);
     if(length>4096){buffer.Clear();return;}
     if(buffer.Count<length)return;
     done.Add(buffer.GetRange(0,length).ToArray());
     buffer.RemoveRange(0,length);
    }
   }
  }
 }

 // ARIB STD-B24 8ビット符号の復号（SI文字列用）。
 // 初期状態: G0=漢字、G1=英数、G2=ひらがな、G3=カタカナ、GL=G0、GR=G2。
 public static class AribText {
  enum Set {Unknown,Kanji,Alphanumeric,Hiragana,Katakana,Mosaic,PropAlphanumeric,PropHiragana,PropKatakana,JisKatakana,Plane1,Plane2,Symbols,Drcs,Macro}
  static Set Designate(int finalByte) => finalByte switch {
   0x42=>Set.Kanji,0x4A=>Set.Alphanumeric,0x30=>Set.Hiragana,0x31=>Set.Katakana,
   0x32 or 0x33 or 0x34 or 0x35=>Set.Mosaic,0x36=>Set.PropAlphanumeric,
   0x37=>Set.PropHiragana,0x38=>Set.PropKatakana,0x49=>Set.JisKatakana,
   0x39=>Set.Plane1,0x3A=>Set.Plane2,0x3B=>Set.Symbols,_=>Set.Unknown};
  static bool IsTwoByte(Set set)=>set==Set.Kanji||set==Set.Plane1||set==Set.Plane2||set==Set.Symbols||set==Set.Drcs;

  public static string Decode(ReadOnlySpan<byte> data) {
   var g=new[]{Set.Kanji,Set.Alphanumeric,Set.Hiragana,Set.Katakana};
   int gl=0,gr=2,single=-1;
   var euc=new List<byte>();var result=new StringBuilder();
   void Flush() {
    if(euc.Count==0)return;
    result.Append(Encoding.GetEncoding(51932).GetString(euc.ToArray()));
    euc.Clear();
   }
   void Put(Set set,int c1,int c2) {
    switch(set) {
     case Set.Kanji:case Set.Plane1:
     euc.Add((byte)(c1|0x80));euc.Add((byte)(c2|0x80));break;
     case Set.Hiragana:case Set.PropHiragana:
     euc.Add(0xA4);euc.Add((byte)(c1|0x80));break;
     case Set.Katakana:case Set.PropKatakana:
     euc.Add(0xA5);euc.Add((byte)(c1|0x80));break;
     case Set.Alphanumeric:case Set.PropAlphanumeric:
     euc.Add((byte)c1);break;
     case Set.JisKatakana:
     euc.Add(0x8E);euc.Add((byte)(c1|0x80));break;
     case Set.Symbols:
     Flush();result.Append(Symbol(c1,c2));break;
     case Set.Macro:
     break;
     default:
     Flush();result.Append('□');break;
    }
   }
   int i=0;
   while(i<data.Length) {
    int b=data[i++];
    if(b==0x1B) { // ESC
     if(i>=data.Length)break;
     int c=data[i++];
     if(c==0x6E)gl=2;else if(c==0x6F)gl=3;
     else if(c==0x7E)gr=1;else if(c==0x7D)gr=2;else if(c==0x7C)gr=3;
     else if(c>=0x28&&c<=0x2B) { // ESC ( X 等: G0..G3 へ指示
      if(i>=data.Length)break;
      int f=data[i++];
      if(f==0x20) { // DRCS指示 ESC ( SP F
       if(i>=data.Length)break;
       int d=data[i++];g[c-0x28]=d==0x70?Set.Macro:Set.Drcs;
      }else g[c-0x28]=Designate(f);
     }else if(c==0x24) { // ESC $...
      if(i>=data.Length)break;
      int c2=data[i++];
      if(c2>=0x28&&c2<=0x2B) {
       if(i>=data.Length)break;
       int f=data[i++];
       if(f==0x20) { // ESC $ ( SP F: DRCS
        if(i>=data.Length)break;
        int d=data[i++];g[c2-0x28]=d==0x70?Set.Macro:Set.Drcs;
       }else g[c2-0x28]=Designate(f);
      }else if(c2==0x20) { // ESC $ SP F: DRCSをG0へ
       if(i>=data.Length)break;
       int d=data[i++];g[0]=d==0x70?Set.Macro:Set.Drcs;
      }else g[0]=Designate(c2); // ESC $ F: 2バイト集合をG0へ
     }
     continue;
    }
    if(b==0x0F){gl=0;continue;}
    if(b==0x0E){gl=1;continue;}
    if(b==0x8E){single=2;continue;}
    if(b==0x8F){single=3;continue;}
    if(b==0x0A){euc.Add((byte)'\n');continue;}
    if(b<0x20||b==0x7F||b>=0x80&&b<0xA0)continue; // その他の制御符号は読み飛ばす
    if(b==0x20||b==0xA0){euc.Add((byte)' ');single=-1;continue;}
    bool inGr=b>=0xA1;
    int code=inGr?b-0x80:b;
    Set set=g[inGr?gr:single>=0?single:gl];
    single=-1;
    if(IsTwoByte(set)) {
     if(i>=data.Length)break;
     int b2=data[i++];
     int code2=b2>=0xA1?b2-0x80:b2;
     if(code<0x21||code>0x7E||code2<0x21||code2>0x7E)continue;
     Put(set,code,code2);
    }else {
     if(code<0x21||code>0x7E)continue;
     Put(set,code,0);
    }
   }
   Flush();
   return result.ToString().TrimEnd(' ','　');
  }

  static string Symbol(int c1,int c2) {
   int code=(c1<<8)|c2;
   if(code>=0x7A50&&code<0x7A50+SymbolsA.Length)return SymbolsA[code-0x7A50];
   if(code>=0x7C21&&code<0x7C21+SymbolsB.Length)return SymbolsB[code-0x7C21];
   return "□";
  }
  static readonly string[] SymbolsA={
   "[HV]","[SD]","[Ｐ]","[Ｗ]","[MV]","[手]","[字]","[双]",
   "[デ]","[Ｓ]","[二]","[多]","[解]","[SS]","[Ｂ]","[Ｎ]",
   "■","●","[天]","[交]","[映]","[無]","[料]","[年齢制限]",
   "[前]","[後]","[再]","[新]","[初]","[終]","[生]","[販]",
   "[声]","[吹]","[PPV]","(秘)","ほか"};
  static readonly string[] SymbolsB={
   "→","←","↑","↓","○","●","年","月","日","円","㎡","立方ｍ","㎝","平方㎝","立方㎝","０.",
   "１.","２.","３.","４.","５.","６.","７.","８.","９.","氏","副","元","故","前","新","０,",
   "１,","２,","３,","４,","５,","６,","７,","８,","９,","(社)","(財)","(有)","(株)","(代)","(問)","＞",
   "＜","","◇","^2","^3","(CD)","(vn)","(ob)","(cb)","(ce","mb)","(hp)","(br)","(p)","(s)",
   "(ms)","(t)","(bs)","(b)","(tb)","(tp)","(ds)","(ag)","(eg)","(vo)","(fl)","(ke","y)","(sa","x)","(sy",
   "n)","(or","g)","(pe","r)","(R)","(C)","(箏)","DJ","[演]","Fax"};
 }
}
