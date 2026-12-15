using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using ScreenEcho;

static class RuleScrollSmoke {
    static readonly BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    static T Field<T>(Shell shell,string name){return (T)typeof(Shell).GetField(name,Private).GetValue(shell);}
    static void Set(Shell shell,string name,object value){typeof(Shell).GetField(name,Private).SetValue(shell,value);}
    static void Invoke(Shell shell,string name,params object[] args){typeof(Shell).GetMethod(name,Private).Invoke(shell,args);}
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);Console.WriteLine("PASS: "+message);}
    static void Pump(Shell shell){var frame=new DispatcherFrame();shell.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{frame.Continue=false;}));Dispatcher.PushFrame(frame);shell.UpdateLayout();}
    static T Find<T>(DependencyObject root) where T:DependencyObject {if(root is T)return (T)root;for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){var found=Find<T>(VisualTreeHelper.GetChild(root,i));if(found!=null)return found;}return null;}
    static ScrollViewer Scroll(Shell shell){return Find<ScrollViewer>(Field<Canvas>(shell,"content"));}
    static CheckBox Switch(ScrollViewer scroll,int row,int which){var canvas=Find<Canvas>(((StackPanel)scroll.Content).Children[row]);int index=0;foreach(UIElement child in canvas.Children)if(child is CheckBox){if(index++==which)return (CheckBox)child;}throw new Exception("Missing switch");}
    static EngineState Snapshot(int count,bool follow,bool voice){var apps=new List<AppState>();for(int i=0;i<count;i++)apps.Add(new AppState{Path=@"Z:\ScreenEcho-Scroll-Test\app"+i+".exe",Name="Test app "+i,WindowTitle="Window "+i,Enabled=i==6?follow:true,Communications=i==6?voice:false,Status="Waiting"});return new EngineState{Settings=new Settings(),Monitors=new List<MonitorInfo>(),Endpoints=new List<Endpoint>(),Apps=apps,Windows=new List<WindowInfo>(),Log=new string[0]};}
    static void Publish(Shell shell,EngineState state){Invoke(shell,"OnEngineState",state);Pump(shell);}
    [STAThread] static int Main(){
        Store.Write("settings.json",new Settings());Store.Write("recovery.json",new List<Recovery>());
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};var shell=new Shell(true);
        try{
            Field<RoutingEngine>(shell,"engine").Dispose();Pump(shell);
            shell.ShowActivated=false;shell.WindowStartupLocation=WindowStartupLocation.Manual;shell.Left=-10000;shell.Top=-10000;
            Set(shell,"page",2);Set(shell,"scaleSet",true);shell.Show();Publish(shell,Snapshot(14,true,false));
            var scroll=Scroll(shell);scroll.ScrollToVerticalOffset(730);Pump(shell);double offset=scroll.VerticalOffset;
            Check(offset>500,"long rule list can scroll to middle");
            for(int i=0;i<6;i++){
                bool enabled=i%2!=0;var toggle=Switch(scroll,6,0);toggle.IsChecked=enabled;toggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Publish(shell,Snapshot(14,enabled,false));
                Check(Math.Abs(Scroll(shell).VerticalOffset-offset)<1,"follow toggle retains scroll position "+i);
                Check(ReferenceEquals(scroll,Scroll(shell)),"follow toggle keeps existing controls "+i);
                Check(Switch(scroll,6,0).IsChecked==enabled&&Switch(scroll,6,1).IsEnabled==enabled,"follow and communication controls stay synchronized "+i);
            }
            for(int i=0;i<4;i++){
                bool voice=i%2==0;var toggle=Switch(scroll,6,1);toggle.IsChecked=voice;toggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Publish(shell,Snapshot(14,true,voice));
                Check(ReferenceEquals(scroll,Scroll(shell))&&Math.Abs(scroll.VerticalOffset-offset)<1&&Switch(scroll,6,1).IsChecked==voice,"communication toggle retains position and state "+i);
            }
            scroll.ScrollToVerticalOffset(offset+100);Pump(shell);offset=scroll.VerticalOffset;Check(offset>800,"scrolling still works after toggles");
            Publish(shell,Snapshot(15,true,false));scroll=Scroll(shell);Check(Math.Abs(scroll.VerticalOffset-offset)<1,"adding rule retains scroll position");
            Publish(shell,Snapshot(14,true,false));scroll=Scroll(shell);Check(Math.Abs(scroll.VerticalOffset-offset)<1,"removing rule retains scroll position");
            Set(shell,"page",0);Invoke(shell,"BuildPage");Pump(shell);Set(shell,"page",2);Invoke(shell,"BuildPage");Pump(shell);scroll=Scroll(shell);
            Check(Math.Abs(scroll.VerticalOffset-offset)<1,"returning to rules restores position");Publish(shell,Snapshot(14,false,false));Check(ReferenceEquals(scroll,Scroll(shell)),"first snapshot after navigation does not rebuild list");
            Publish(shell,Snapshot(1,true,false));Check(Scroll(shell).VerticalOffset==0,"shortened list clamps scroll within content");
            Console.WriteLine("Rule scroll regression passed");return 0;
        }catch(Exception ex){Console.WriteLine("FAIL: "+ex);return 1;}
        finally{Set(shell,"quitRequested",true);Set(shell,"exiting",true);shell.Close();Field<RoutingEngine>(shell,"engine").Dispose();app.Shutdown();}
    }
}


