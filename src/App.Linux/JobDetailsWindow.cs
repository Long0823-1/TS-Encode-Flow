using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using TsEncodeFlow;

namespace EncodeFlow.App.Linux;

// Windows版 JobCard.Details 相当：ジョブ情報と最近の詳細ログを表示する。
sealed class JobDetailsWindow:Window {
 readonly Job job;readonly TextBox body;
 public JobDetailsWindow(Job job) {
  this.job=job;Title="変換の詳細";Width=960;Height=720;
  body=new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,FontFamily=new FontFamily("monospace"),FontSize=12};
  var grid=new Grid {RowDefinitions=new RowDefinitions("Auto,*,Auto"),RowSpacing=12,Margin=new Thickness(24)};
  var heading=Ui.Text(job.Metadata?.Title??Path.GetFileName(job.Input),20,bold:true);Grid.SetRow(heading,0);
  Grid.SetRow(body,1);
  var buttons=Ui.Row(Ui.Button("ログを更新",Reload),Ui.Button("閉じる",Close));Grid.SetRow(buttons,2);
  grid.Children.Add(heading);grid.Children.Add(body);grid.Children.Add(buttons);
  Content=grid;Reload();
 }
 void Reload() {
  var j=job;
  string repair=j.TimelineRepair==null?"":"\n時刻補正："+j.TimelineRepair.OriginalSeconds.ToString("F3")+"秒 → "+j.TimelineRepair.RepairedSeconds.ToString("F3")+"秒\n"+j.TimelineRepair.Warning;
  string data="入力："+j.Input+"\n出力："+j.Output+"\n設定元："+(j.PresetSource=="bat"?"録画後BAT（作成時の固定設定）":j.PresetSource=="watch"?"フォルダー監視":j.PresetSource=="job"?"キューで個別変更":j.PresetSource=="manual"?"手動追加":"旧バージョンのため記録なし")+"\nプリセット："+j.Preset.Name+"\nファイル名マクロ："+j.FileName+"\n\n"+j.Message+repair+"\n字幕の警告："+j.Metadata?.SubtitleWarning+"\n逆テレシネ："+j.Telecine?.Reason+"\n\n情報元："+j.Metadata?.Source+"\n番組開始："+j.Metadata?.Start+"\n局名："+j.Metadata?.Channel+"\n\n"+j.Command;
  try {
   if(File.Exists(j.LogFile)){using var f=new FileStream(j.LogFile,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);if(f.Length>30000)f.Seek(-30000,SeekOrigin.End);using var reader=new StreamReader(f);data+="\n\n最近のログ\n"+reader.ReadToEnd();}
   else data+="\n\nログファイルはまだありません。";
  }catch(Exception e){data+="\n\nログを読み取れません："+e.Message;}
  body.Text=data;body.CaretIndex=data.Length;
 }
}
