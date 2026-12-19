using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Campus {
    internal sealed partial class Desktop {
        private bool editing,saving,loading,reset,unreadable;
        private CheckBox[] choices;
        private TextBox entries;
        private TextBlock help;
        private Button save;
        private void BindEditor() {
            entries=El<TextBox>("Entries");
            save=El<Button>("SaveRules");
            help=El<TextBlock>("Help");
            var stack=El<StackPanel>("Choices");
            choices=Routing.Networks.Select(n=>new CheckBox { Content=n }).ToArray();
            foreach(var box in choices) {
                stack.Children.Add(box);
                box.Checked+=delegate { ValidateSelection(); };
                box.Unchecked+=delegate { ValidateSelection(); };
            }
            entries.TextChanged+=delegate { ValidateSelection(); };
            El<Button>("Rules").Click+=delegate { OpenEditor(); };
            El<Button>("Back").Click+=delegate { LeaveEditor(); };
            El<Button>("Reset").Click+=delegate { reset=true; Fill(Preferences.Defaults()); };
            save.Click+=async delegate { await SaveEditor(); };
            View.PreviewKeyDown+=delegate(object sender,KeyEventArgs e) {
                if (!editing || saving) return;
                if (e.Key==Key.Escape) { LeaveEditor(); e.Handled=true; }
            };
        }
        private void Fill(Preferences rules) {
            loading=true;
            foreach(var box in choices) box.IsChecked=rules.Selected.Contains((string)box.Content);
            entries.Text=String.Join(Environment.NewLine,rules.Selected.Except(Routing.Networks));
            loading=false;
            ValidateSelection();
        }
        internal void OpenEditor() {
            if (busy || checking || editing || closed) return;
            editing=true;
            reset=false; unreadable=false;
            El<Grid>("Overview").Visibility=Visibility.Collapsed;
            El<Grid>("Editor").Visibility=Visibility.Visible;
            try { Fill(service.GetRules()); }
            catch(Exception ex) {
                unreadable=true;
                Fill(Preferences.Defaults());
                help.Text="无法读取设置。请检查文件权限，或点击“恢复默认”后保存。";
                help.ToolTip=Short(ex.Message);
                help.Foreground=Color("#A64D24");
                save.IsEnabled=false;
            }
            choices[0].Focus();
        }
        private void LeaveEditor() {
            if (saving) return;
            editing=false;
            El<Grid>("Editor").Visibility=Visibility.Collapsed;
            El<Grid>("Overview").Visibility=Visibility.Visible;
            El<Button>("Rules").Focus();
        }
        internal Preferences ValidateSelection() {
            if (loading || !editing || saving) return null;
            if (unreadable && !reset) return null;
            help.ToolTip=null;
            var checkedRows=choices.Where(c=>c.IsChecked==true).Select(c=>(string)c.Content).ToArray();
            El<TextBlock>("Count").Text="已选 "+checkedRows.Length+" / "+choices.Length;
            El<TextBlock>("Example").Visibility=String.IsNullOrEmpty(entries.Text)?Visibility.Visible:Visibility.Collapsed;
            try {
                var input=entries.Text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
                var wanted=new Preferences(checkedRows.Concat(input));
                if (net!=null) wanted.CheckGateway(net.Gateway);
                help.Text="共 "+wanted.Selected.Length+" 个网段  ·  仅保存在本机，下次连接时生效";
                help.Foreground=Color("#526982"); save.IsEnabled=true;
                return wanted;
            } catch(InvalidOperationException e) {
                help.Text=e.Message; help.Foreground=Color("#A64D24"); save.IsEnabled=false;
                return null;
            }
        }
        internal async Task SaveEditor() {
            if (!editing || saving || closed) return;
            var plan=ValidateSelection();
            if (plan==null) return;
            saving=true;
            El<Grid>("Editor").IsEnabled=false;
            try {
                await Task.Run(()=>service.SaveRules(plan.Selected,reset));
            } catch (Exception ex) {
                help.Text=Short(ex.Message); help.Foreground=Color("#A64D24");
                return;
            } finally { saving=false; El<Grid>("Editor").IsEnabled=true; }
            LeaveEditor();
            await Refresh(true);
            if (networkError=="" && statusError=="") {
                notice="分流设置已保存，下次连接时生效。";
                warning=false; Paint();
            }
        }
    }
}
