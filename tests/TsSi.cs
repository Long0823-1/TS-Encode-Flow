using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using TsEncodeFlow;
static partial class Tests {
 static void TsSiTests(string root) {
  // ARIB STD-B24: 実放送のサービス名（LS1RでGRへ英数を呼び、GLは漢字のまま）。
  byte[] nhk={0x1B,0x7E,0xCE,0xC8,0xCB,0x41,0x6D,0x39,0x67,0xB1,0x21,0x26,0x45,0x6C,0x35,0x7E};
  Check(AribText.Decode(nhk)=="NHK総合1・東京","B24 service name decodes with LS1R alphanumeric in GR");
  // 漢字 + 追加シンボル[字]（ESC $ ; でG0へ追加シンボルを指示しLS0で呼び戻す）。
  byte[] title={0x25,0x46,0x25,0x6C,0x25,0x53,0x42,0x4E,0x41,0x60,0x1B,0x24,0x3B,0x0F,0x7A,0x56};
  Check(AribText.Decode(title)=="テレビ体操[字]","B24 kanji title with additional symbol [字]");
  // GR初期状態はひらがな（0xA4=う等、JIS X 0208 4区への対応）。
  byte[] hira={0xA2,0xA4,0xA6,0xA8,0xAA};
  Check(AribText.Decode(hira)=="あいうえお","B24 hiragana in GR by initial state");
  // SOでG1（英数）をGLへ、SIで漢字へ戻す。
  byte[] mixed={0x0E,(byte)'A',(byte)'B',0x0F,0x45,0x6C};
  Check(AribText.Decode(mixed)=="AB東","B24 LS1/LS0 switching between alphanumeric and kanji");
  // 合成TS: SDT（局名）+ EIT p/f（現在番組）から局情報・番組情報を読む。
  string ts=Path.Combine(root,"si.ts");
  using(var fs=new FileStream(ts,FileMode.Create,FileAccess.Write)) {
   WriteSection(fs,0x11,SdtSection(32736,32736,1024,nhk));
   WriteSection(fs,0x12,EitSection(32736,32736,1024,0,20978,title));
   WriteSection(fs,0x12,EitSection(32736,32736,1024,1,20979,new byte[]{0x3C,0x21}));
  }
  var m=new Metadata {ServiceId=1024,TransportId=32736,Duration=300};
  TsSiReader.Fill(ts,m,CancellationToken.None);
  Check(m.NetworkId==32736&&m.Channel=="NHK総合1・東京","SDT gives network id and station name");
  Check(m.Title=="テレビ体操[字]"&&m.EventId==20978,"EIT present event gives programme title");
  Check(m.Start==new DateTime(2026,12,6,13,5,0),"EIT start time (MJD+BCD) is decoded");
  // 旧キー（NetworkId=0）で登録されたロゴ・範囲への代替参照。
  string data=Path.Combine(root,"LegacyLogo");Directory.CreateDirectory(Path.Combine(data,"Logos"));
  string legacy="0-16528-211-1920x1080-8B264434676215BE";
  WriteFakeLgd(Path.Combine(data,"Logos",legacy+"-v0001.lgd"),1700,40,180,50);
  File.WriteAllText(Path.Combine(data,"Logos",legacy+".latest"),"1\n"+legacy+"-v0001.lgd\n");
  Store.Save(Path.Combine(data,"Logos",legacy+".area.json"),new StationLogo {Key=legacy,Channel="",Width=1920,Height=1080,Area=new LogoArea {X=1700,Y=40,Width=180,Height=50}});
  var job=new Job {Input="in.ts",Metadata=new Metadata {NetworkId=4,TransportId=16528,ServiceId=211,Width=1920,Height=1080,Channel="ＢＳ１１イレブン"}};
  Check(StationLogos.Find(data,job)?.EndsWith(legacy+"-v0001.lgd")==true,"legacy zero-network LGD is found after station info resolves");
  Check(StationLogos.Read(data,job).Area?.X==1700,"legacy zero-network logo area is found after station info resolves");
 }
 static void ToolSelectTests() {
  var ffmpeg=ToolInstaller.Packages.Single(p=>p.Id=="ffmpeg");
  string[] assets={"checksums.sha256","ffmpeg-master-latest-win64-gpl.zip","ffmpeg-master-latest-win64-gpl-shared.zip","ffmpeg-n8.1-latest-win64-gpl-8.1.zip","ffmpeg-n8.1-latest-win64-gpl-shared-8.1.zip","ffmpeg-n9.1-latest-win64-gpl-9.1.zip","ffmpeg-n9.1-latest-win64-gpl-shared-9.1.zip","ffmpeg-n9.1-latest-winarm64-gpl-9.1.zip","ffmpeg-n9.1-latest-linux64-gpl-9.1.tar.xz"};
  Check(ToolInstaller.SelectAsset(ffmpeg.Repo,assets,ffmpeg.Pattern)=="ffmpeg-n9.1-latest-win64-gpl-9.1.zip","FFmpeg asset selection picks newest stable win64 gpl build");
  bool rejected=false;try{ToolInstaller.SelectAsset("x/y",new[]{"a.zip","b.zip"},@".*\.zip$");}catch(InvalidDataException){rejected=true;}
  Check(rejected,"ambiguous tool assets without versions are still rejected");
 }
 static byte[] Section(byte tableId,List<byte> body) {
  int length=body.Count+4;
  var s=new List<byte>{tableId,(byte)(0xB0|(length>>8)),(byte)length};
  s.AddRange(body);
  uint crc=0xFFFFFFFF;
  foreach(byte b in s){crc^=(uint)b<<24;for(int k=0;k<8;k++)crc=(crc&0x80000000)!=0?(crc<<1)^0x04C11DB7:crc<<1;}
  s.Add((byte)(crc>>24));s.Add((byte)(crc>>16));s.Add((byte)(crc>>8));s.Add((byte)crc);
  return s.ToArray();
 }
 static byte[] SdtSection(int onid,int tsid,int sid,byte[] name) {
  var body=new List<byte>{(byte)(tsid>>8),(byte)tsid,0xC1,0,0,(byte)(onid>>8),(byte)onid,0xFF};
  var desc=new List<byte>{0x48,(byte)(3+name.Length),1,0,(byte)name.Length};desc.AddRange(name);
  body.AddRange(new byte[]{(byte)(sid>>8),(byte)sid,0xFC,(byte)(0x80|(desc.Count>>8)),(byte)desc.Count});
  body.AddRange(desc);
  return Section(0x42,body);
 }
 static byte[] EitSection(int onid,int tsid,int sid,int section,int eventId,byte[] name) {
  var body=new List<byte>{(byte)(sid>>8),(byte)sid,0xC1,(byte)section,1,(byte)(tsid>>8),(byte)tsid,(byte)(onid>>8),(byte)onid,1,0x4E};
  int mjd=(int)(new DateTime(2026,12,6)-new DateTime(1858,11,17)).TotalDays;
  var desc=new List<byte>{0x4D,(byte)(5+name.Length),(byte)'j',(byte)'p',(byte)'n',(byte)name.Length};
  desc.AddRange(name);desc.Add(0);
  body.AddRange(new byte[]{(byte)(eventId>>8),(byte)eventId,(byte)(mjd>>8),(byte)mjd,0x13,0x05,0x00,0x00,0x05,0x00,(byte)(0x80|(desc.Count>>8)),(byte)desc.Count});
  body.AddRange(desc);
  return Section(0x4E,body);
 }
 static void WriteSection(FileStream fs,int pid,byte[] section) {
  var payload=new List<byte>{0};payload.AddRange(section);
  while(payload.Count%184!=0)payload.Add(0xFF);
  for(int at=0;at<payload.Count;at+=184) {
   var packet=new byte[188];packet[0]=0x47;
   packet[1]=(byte)((at==0?0x40:0)|(pid>>8));packet[2]=(byte)pid;packet[3]=0x10;
   payload.CopyTo(at,packet,4,184);
   fs.Write(packet,0,188);
  }
 }
}
