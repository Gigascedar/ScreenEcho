using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ScreenEcho {
    public sealed partial class Shell {
        sealed class FocusChoice {public string Path,Name;public override string ToString(){return Name;}}
        sealed class LimitChoice {public float? Value;public string Name;public override string ToString(){return Name;}}
        string selectedFocusPath;int selectedFocusLevel=1;TextBlock focusStatus;Button focusStart;ComboBox focusApp,focusIntensity;
        ScrollViewer limitAppsScroll,limitDevicesScroll;double limitAppsOffset,limitDevicesOffset;
        void ClearPolicyPage(){
            if(limitAppsScroll!=null)limitAppsOffset=limitAppsScroll.VerticalOffset;
            if(limitDevicesScroll!=null)limitDevicesOffset=limitDevicesScroll.VerticalOffset;
            limitAppsScroll=limitDevicesScroll=null;focusStatus=null;focusStart=null;focusApp=focusIntensity=null;
        }
        List<FocusChoice> AvailableFocusApps(){
            if(state==null)return new List<FocusChoice>();
            return state.Sessions.Where(s=>s.State!=2&&!string.IsNullOrEmpty(s.Path)).Select(s=>s.Path)
                .Concat(state.Apps.Select(a=>a.Path)).Concat(state.Settings.AppLimits.Keys)
                .Where(p=>!string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(p=>new FocusChoice{Path=p,Name=System.IO.Path.GetFileNameWithoutExtension(p)}).OrderBy(a=>a.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        string PolicyStructure(){
            if(state==null||page!=6)return "";
            return "|"+string.Join(";",AvailableFocusApps().Select(a=>a.Path))+"|"+string.Join(";",state.Settings.AppLimits.OrderBy(x=>x.Key).Select(x=>x.Key+x.Value))+"|"+string.Join(";",state.Settings.DeviceLimits.OrderBy(x=>x.Key).Select(x=>x.Key+x.Value))+"|"+state.FocusPath+"|"+state.FocusRecoveryPending;
        }
        ComboBox LimitCombo(float? value,Action<float?> apply){
            var combo=new ComboBox{Width=117,Height=31};combo.Items.Add(new LimitChoice{Name="不限制",Value=null});
            for(int i=5;i<100;i+=5)combo.Items.Add(new LimitChoice{Name=i+"%",Value=i/100f});
            combo.Items.Add(new LimitChoice{Name="0%（无声）",Value=0});
            if(value.HasValue&&!combo.Items.Cast<LimitChoice>().Any(c=>c.Value.HasValue&&Math.Abs(c.Value.Value-value.Value)<.001f))combo.Items.Add(new LimitChoice{Name=Math.Round(value.Value*100)+"%",Value=value});
            combo.SelectedItem=combo.Items.Cast<LimitChoice>().FirstOrDefault(c=>c.Value==value)??combo.Items[0];
            combo.SelectionChanged+=delegate{if(!building&&combo.SelectedItem is LimitChoice)apply(((LimitChoice)combo.SelectedItem).Value);};
            combo.ToolTip="最大 Windows 音量百分比。解除限制不会主动提高当前音量。";return combo;
        }
        void VolumePolicyWorkspace(){
            var focus=Card(864,151,10);var p=new Canvas();focus.Content(p);Put(content,focus,0,82);
            Put(p,Label("临时音频聚焦",15,0,Copper),16,11);
            Put(p,Label("手动选中一个应用，其他活动应用的音量按原始比例降低；结束时仅恢复未被手动修改的会话。",11,820,Theme.Muted),16,43);
            focusApp=new ComboBox{Width=360,Height=33};foreach(var app in AvailableFocusApps())focusApp.Items.Add(app);
            if(state!=null&&!string.IsNullOrEmpty(state.FocusPath))selectedFocusPath=state.FocusPath;
            focusApp.SelectedItem=focusApp.Items.Cast<FocusChoice>().FirstOrDefault(a=>a.Path==selectedFocusPath)??(focusApp.Items.Count>0?focusApp.Items[0]:null);
            focusApp.SelectionChanged+=delegate{if(focusApp.SelectedItem is FocusChoice)selectedFocusPath=((FocusChoice)focusApp.SelectedItem).Path;};
            focusApp.ToolTip="选择保持正常音量的应用；其他活动应用暂时降低音量";
            focusIntensity=new ComboBox{Width=200,Height=33};foreach(string option in new[]{"背景音保留 20%","背景音保留 35%","背景音保留 50%","背景音保留 65%","背景音保留 80%"})focusIntensity.Items.Add(option);
            float[] factors={.2f,.35f,.5f,.65f,.8f};
            if(state!=null&&!string.IsNullOrEmpty(state.FocusPath)){int index=Array.FindIndex(factors,f=>Math.Abs(f-state.FocusFactor)<.01);if(index>=0)selectedFocusLevel=index;}
            focusIntensity.SelectedIndex=selectedFocusLevel;focusIntensity.SelectionChanged+=delegate{if(focusIntensity.SelectedIndex>=0)selectedFocusLevel=focusIntensity.SelectedIndex;};
            focusStart=Compact("开始聚焦",delegate{if(state==null)return;if(!string.IsNullOrEmpty(state.FocusPath)||state.FocusRecoveryPending){engine.StopFocus();return;}var choice=focusApp.SelectedItem as FocusChoice;if(choice!=null)engine.StartFocus(choice.Path,factors[Math.Max(0,focusIntensity.SelectedIndex)]);},138,Copper);
            Put(p,focusApp,16,70);Put(p,focusIntensity,392,70);Put(p,focusStart,704,70);
            focusStatus=Label("尚未开启聚焦",11,822,Teal);Put(p,focusStatus,16,117);
            Put(content,Label("最大音量限制",15,0,Copper),0,251);Put(content,Label("限制为 Windows 音量百分比，后台持续检查；不会自动提高音量。",11,620,Theme.Muted),126,254);
            var left=Card(424,361,10);var right=Card(424,361,10);var lp=new Canvas();var rp=new Canvas();left.Content(lp);right.Content(rp);Put(content,left,0,281);Put(content,right,440,281);
            Put(lp,Label("输出设备",14,0,Teal),16,12);Put(rp,Label("应用（跨所有输出）",14,0,Violet),16,12);
            var devices=new StackPanel();limitDevicesScroll=new ScrollViewer{Width=397,Height=315,Content=devices};Put(lp,limitDevicesScroll,12,38);
            var apps=new StackPanel();limitAppsScroll=new ScrollViewer{Width=397,Height=315,Content=apps};Put(rp,limitAppsScroll,12,38);
            if(state!=null){
                var ids=state.Endpoints.Select(e=>e.Id).Concat(state.Settings.DeviceLimits.Keys).Distinct(StringComparer.OrdinalIgnoreCase);
                foreach(var id in ids){
                    string stable=id;float stored;float? value=state.Settings.DeviceLimits.TryGetValue(id,out stored)?(float?)stored:null;
                    var row=new Canvas{Width=388,Height=51};devices.Children.Add(row);var name=Label(NameOf(id),11,250);name.ToolTip=NameOf(id);Put(row,name,3,15);Put(row,LimitCombo(value,v=>engine.SetDeviceLimit(stable,v)),265,10);Put(row,new Border{Width=385,Height=1,Background=PanelStroke,Opacity=.6},1,50);
                }
                foreach(var app in AvailableFocusApps()){
                    string path=app.Path;float stored;float? value=state.Settings.AppLimits.TryGetValue(path,out stored)?(float?)stored:null;
                    var row=new Canvas{Width=388,Height=51};apps.Children.Add(row);Put(row,AppMark(path,18),3,15);var name=Label(app.Name,12,225);name.ToolTip=path;Put(row,name,29,15);Put(row,LimitCombo(value,v=>engine.SetAppLimit(path,v)),265,10);Put(row,new Border{Width=385,Height=1,Background=PanelStroke,Opacity=.6},1,50);
                }
            }
            if(devices.Children.Count==0)devices.Children.Add(Label("暂无可用设备",12,0,Theme.Muted));
            if(apps.Children.Count==0)apps.Children.Add(Label("打开应用或添加应用规则后即可设置",11,0,Theme.Muted));
            var aScroll=limitAppsScroll;var dScroll=limitDevicesScroll;Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(delegate{if(limitAppsScroll==aScroll)aScroll.ScrollToVerticalOffset(limitAppsOffset);if(limitDevicesScroll==dScroll)dScroll.ScrollToVerticalOffset(limitDevicesOffset);}));
            PolicyLive();
        }
        void PolicyLive(){
            if(state==null||focusStart==null)return;
            bool active=!string.IsNullOrEmpty(state.FocusPath);focusStart.Content=active||state.FocusRecoveryPending?"结束 / 恢复":"开始聚焦";
            focusStart.IsEnabled=active||state.FocusRecoveryPending||(focusApp!=null&&focusApp.Items.Count>0);
            if(focusApp!=null)focusApp.IsEnabled=!active&&!state.FocusRecoveryPending;
            if(focusIntensity!=null)focusIntensity.IsEnabled=!active&&!state.FocusRecoveryPending;
            if(focusStatus!=null){focusStatus.Text=active?"聚焦中 · "+System.IO.Path.GetFileNameWithoutExtension(state.FocusPath)+" · 已降低 "+state.FocusCount+" 个会话":state.FocusRecoveryPending?"等待恢复部分音量":"尚未开启聚焦";focusStatus.Foreground=active?Green:state.FocusRecoveryPending?Amber:Theme.Muted;}
        }
    }
}
