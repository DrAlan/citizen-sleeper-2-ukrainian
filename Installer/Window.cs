using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.ComponentModel;
using System.Threading;
using System.Reflection;

[assembly: AssemblyTitle("Citizen Sleeper 2 • Українська локалізація")]
[assembly: AssemblyProduct("CS2 UA • Неофіційний переклад")]
[assembly: AssemblyVersion("0.60.0.7")]
[assembly: AssemblyFileVersion("0.60.0.7")]
[assembly: AssemblyInformationalVersion("0.60.0-beta.7")]

namespace SetupUA
{
    // Keep the native radio group behaviour, keyboard navigation and accessible state.
    internal sealed class ActionChoice : RadioButton
    {
        internal readonly Mode Operation;
        bool hovering;

        internal ActionChoice(Mode mode, string title, string note, int row)
        {
            Operation=mode;
            Text=AccessibleName=title;
            AccessibleDescription=note;
            AccessibleRole=AccessibleRole.RadioButton;
            AutoSize=false;
            AutoCheck=true;
            TabIndex=row;
            Bounds=new Rectangle(0,row*48,656,42);
            Cursor=Cursors.Hand;
            Font=new Font("Segoe UI",10.5f,FontStyle.Bold);
            FlatStyle=FlatStyle.Flat;
            UseVisualStyleBackColor=false;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw,true);
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovering=true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovering=false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnCheckedChanged(EventArgs e) { base.OnCheckedChanged(e); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            ChoiceDrawing.Paint(e.Graphics,ClientSize,Text,AccessibleDescription,Font,
                Parent==null?Font:Parent.Font,Checked,Enabled,hovering,Focused && ShowFocusCues);
        }
    }

    internal static class ChoiceDrawing
    {
        internal static void Paint(Graphics g,Size size,string title,string note,Font main,Font small,
            bool selected,bool enabled,bool hover,bool focus)
        {
            if(size.Height<8 || size.Width<50) return;
            float scale=size.Height/42f;
            Color gold=Color.FromArgb(255,216,48), muted=Color.FromArgb(190,203,215);
            Color bg=selected ? Color.FromArgb(50,46,29) :
                hover && enabled ? Color.FromArgb(42,55,67) : Color.FromArgb(30,38,46);
            Color edge=selected ? gold : hover && enabled ? muted : Color.FromArgb(79,94,107);
            if(!enabled) { edge=Color.FromArgb(80,90,99); gold=muted=Color.FromArgb(154,165,175); }
            int border=Math.Max(1,(int)Math.Round((selected ? 2 : 1)*scale));
            using(var outline=new SolidBrush(edge)) g.FillRectangle(outline,0,0,size.Width,size.Height);
            using(var fill=new SolidBrush(bg)) g.FillRectangle(fill,border,border,size.Width-2*border,size.Height-2*border);
            if(focus && enabled)
            {
                int margin=border+(int)Math.Ceiling(2*scale);
                using(var p=new Pen(Color.White){ DashStyle=DashStyle.Dot })
                    g.DrawRectangle(p,margin,margin,size.Width-2*margin-1,size.Height-2*margin-1);
            }
            var old=g.SmoothingMode;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var ring=new Pen(selected ? gold : muted,2*scale))
                g.DrawEllipse(ring,16*scale,12*scale,18*scale,18*scale);
            if(selected) using(var dot=new SolidBrush(gold)) g.FillEllipse(dot,20*scale,16*scale,10*scale,10*scale);
            g.SmoothingMode=old;
            float left=47*scale, right=size.Width-16*scale;
            using(var fmt=new StringFormat { LineAlignment=StringAlignment.Center, FormatFlags=StringFormatFlags.NoWrap,
                Trimming=StringTrimming.EllipsisCharacter })
            using(var ink=new SolidBrush(!enabled ? muted : selected ? gold : Color.White))
            {
                g.DrawString(title,main,ink,new RectangleF(left,0,right-left,size.Height),fmt);
                float noteLeft=left+g.MeasureString(title,main).Width+14*scale;
                if(right-noteLeft>=g.MeasureString(note,small).Width)
                {
                    ink.Color=muted;
                    fmt.Alignment=StringAlignment.Far;
                    g.DrawString(note,small,ink,new RectangleF(noteLeft,0,right-noteLeft,size.Height),fmt);
                }
            }
        }
    }

    internal sealed class Window : Form
    {
        static readonly Color Base=Color.FromArgb(17,22,27), Card=Color.FromArgb(30,38,46),
            Yellow=Color.FromArgb(255,216,48), Faded=Color.FromArgb(187,200,211);
        readonly ComboBox location=new ComboBox();
        readonly TextBox details=new TextBox();
        Paths.Results lookup;
        readonly Panel actions=new Panel();
        readonly CheckBox clean=new CheckBox();
        readonly ActionChoice full;
        readonly Button browse, find, commit, cancel;
        readonly Label heading;
        readonly Package pkg;
        Plan approved;
        bool working, complete;
        const string Title="Українська локалізація";

        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                bool first;
                using (var mutex=new Mutex(true,@"Local\CS2UA_Setup_2442460",out first))
                {
                    if(!first) { MessageBox.Show("Установник уже запущено.",Title); return; }
                    Application.Run(new Window(new Package()));
                    GC.KeepAlive(mutex);
                }
            }
            catch (Exception ex) { MessageBox.Show(ex.Message,Title,MessageBoxButtons.OK,MessageBoxIcon.Error); }
        }

        Label Caption(string text,int x,int y,int w,int h,float size,Color color)
        {
            Label l=new Label { Text=text, ForeColor=color, Font=new Font("Segoe UI",size,FontStyle.Bold),
                Bounds=new Rectangle(x,y,w,h), AutoEllipsis=true, TextAlign=ContentAlignment.MiddleLeft };
            Controls.Add(l);
            return l;
        }
        Button MakeButton(string name,int x,int y,int width,bool primary)
        {
            Button b = new Button { Bounds=new Rectangle(x,y,width,40), Text=name, FlatStyle=FlatStyle.Flat,
                BackColor=primary?Yellow:Card, ForeColor=primary?Base:Color.White, Cursor=Cursors.Hand,
                UseVisualStyleBackColor=false,Font=new Font("Segoe UI",10,FontStyle.Bold) };
            b.FlatAppearance.BorderSize=0;
            b.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(255,230,110):Color.FromArgb(55,69,81);
            Controls.Add(b);
            return b;
        }
        internal Window(Package package)
        {
            pkg=package;
            SuspendLayout();
            AutoScaleMode=AutoScaleMode.Dpi;
            AutoScaleDimensions=new SizeF(96,96);
            Text="Citizen Sleeper 2   /   "+Title;
            StartPosition=FormStartPosition.CenterScreen;
            ClientSize=new Size(716,646);
            FormBorderStyle=FormBorderStyle.FixedSingle;
            AutoScroll=true;
            MaximizeBox=false;
            BackColor=Base; ForeColor=Color.White;
            Font=new Font("Segoe UI",10.5f);
            ShowIcon=false;
            Controls.Add(new Panel{Bounds=new Rectangle(0,0,716,5),BackColor=Yellow});
            Caption("CITIZEN SLEEPER 2    /    STARWARD VECTOR",30,20,485,22,9.5f,Yellow);
            Caption("0.60.0-beta.7",555,20,130,22,9.5f,Faded).TextAlign=ContentAlignment.MiddleRight;
            Caption(Title,28,42,650,46,22,Color.White);
            Caption("STEAM    /    WINDOWS x64        •        ГРА  1.2.26        •        ПЛАГІН  0.6.1        •        ТЕКСТИ  60",30,90,658,22,9,Faded);
            Caption("Папка гри",30,118,650,22,10,Color.White);
            location.DropDownStyle=ComboBoxStyle.DropDown;
            location.Bounds=new Rectangle(30,151,413,32); location.Font=new Font("Segoe UI",10.5f);
            location.DropDownWidth=655;
            location.MaxDropDownItems=5;
            location.AccessibleName="Папка гри";
            Controls.Add(location);
            find=MakeButton("Знайти",454,144,101,false);
            find.Click+=delegate { SearchForGame(); };
            browse=MakeButton("Вибрати…",566,144,120,false);
            browse.Click+=delegate
            {
                using (var d=new FolderBrowserDialog { Description="Виберіть папку, у якій лежить Citizen Sleeper 2.exe", ShowNewFolderButton=false })
                {
                    if(Directory.Exists(location.Text)) d.SelectedPath=location.Text;
                    if(d.ShowDialog(this)==DialogResult.OK) location.Text=d.SelectedPath;
                }
            };
            Caption("Виберіть дію",30,196,656,24,11,Color.White);
            actions.Bounds=new Rectangle(30,226,656,138);
            actions.AccessibleRole=AccessibleRole.Grouping;
            actions.AccessibleName="Виберіть дію";
            actions.Font=new Font("Segoe UI",9.5f);
            var install=new ActionChoice(Mode.Install,"Установити або оновити переклад","Додати BepInEx за потреби",0);
            actions.Controls.Add(install);
            actions.Controls.Add(new ActionChoice(Mode.Remove,"Видалити лише переклад","Залишити BepInEx",1));
            full=new ActionChoice(Mode.Full,"Видалити переклад і BepInEx","Якщо його додав установник",2);
            actions.Controls.Add(full);
            install.Checked=true;
            Controls.Add(actions);
            clean.Text=clean.AccessibleName="Також видалити налаштування, кеш і журнал BepInEx";
            clean.Bounds=new Rectangle(46,369,632,30);
            clean.Font=new Font("Segoe UI",10,FontStyle.Bold);
            clean.Cursor=Cursors.Hand;
            clean.ForeColor=Color.White;
            clean.Enabled=false;
            clean.Visible=false;
            Controls.Add(clean);
            var hint=Caption("Щоб переглянути заплановані зміни, натисніть «Перевірити».",30,369,656,30,9.5f,Faded);
            heading=Caption("",30,403,650,24,10,Yellow);
            details.Multiline=true; details.ReadOnly=true; details.BackColor=Card; details.ForeColor=Color.White;
            details.BorderStyle=BorderStyle.None; details.ScrollBars=ScrollBars.Vertical;
            details.Bounds=new Rectangle(45,446,628,106); details.AccessibleName="Результат перевірки";
            Controls.Add(details);
            Controls.Add(new Panel{Bounds=new Rectangle(30,432,656,134),BackColor=Card});
            details.BringToFront();
            cancel=MakeButton("Закрити",30,586,137,false);
            commit=MakeButton("Перевірити",436,586,250,true);
            cancel.Click+=delegate { if(approved!=null) ResetPreview(); else Close(); };
            commit.Click+=delegate { if(complete) Close(); else Run(); };
            Load+=delegate {
                Rectangle area=Screen.FromControl(this).WorkingArea;
                if(Height>area.Height || Width>area.Width)
                {
                    AutoScrollMinSize=ClientSize;
                    int w=Math.Min(area.Width,Width+SystemInformation.VerticalScrollBarWidth);
                    int h=Math.Min(area.Height,Height);
                    Bounds=new Rectangle(area.Left+(area.Width-w)/2,area.Top+(area.Height-h)/2,w,h);
                }
            };
            Shown+=delegate { SearchForGame(); };
            location.TextChanged+=delegate { clean.Checked=false; ResetPreview(); };
            clean.CheckedChanged+=delegate { clean.ForeColor=clean.Checked ? Yellow : Color.White; ResetPreview(); };
            foreach(ActionChoice choice in actions.Controls)
                choice.CheckedChanged+=delegate(object sender,EventArgs e) {
                    if(!((ActionChoice)sender).Checked) return;
                    clean.Checked=false;
                    clean.Visible=clean.Enabled=full.Checked;
                    hint.Visible=!full.Checked;
                    ResetPreview();
                };
            FormClosing+=delegate(object sender,FormClosingEventArgs args) { if(working) args.Cancel=true; };
            CancelButton=cancel;
            ResetPreview();
            ResumeLayout(true);
        }
        void ShowInfo(string title,string info,bool error)
        {
            heading.Text=title; heading.ForeColor=error?Color.Salmon:Yellow;
            details.Text=info;
            details.Select(0,0);
            details.ScrollToCaret();
        }
        void SearchForGame()
        {
            if (working) return;
            string keep=location.Text;
            ResetPreview();
            Busy(true);
            ShowInfo("Шукаю гру…","Перевіряю бібліотеки Steam і типові папки на локальних дисках.",false);
            var job=new BackgroundWorker();
            job.DoWork+=delegate(object sender,DoWorkEventArgs e) { e.Result=Paths.Discover(); };
            job.RunWorkerCompleted+=delegate(object sender,RunWorkerCompletedEventArgs e)
            {
                Busy(false);
                if (e.Error!=null)
                {
                    ShowInfo("Не вдалося завершити пошук","Виберіть папку гри вручну.\r\n"+e.Error.Message,true);
                    return;
                }
                lookup=(Paths.Results)e.Result;
                location.Items.Clear();
                foreach (string candidate in lookup.Matches) location.Items.Add(candidate);
                location.Text=lookup.Matches.Count==1 ? lookup.Single : (lookup.Matches.Count==0 ? keep : "");
                location.SelectionStart=location.Text.Length;
                location.SelectionLength=0;
                ResetPreview();
                if(lookup.Matches.Count>1 && Visible && ContainsFocus) location.DroppedDown=true;
            };
            job.RunWorkerAsync();
        }
        void ResetPreview()
        {
            approved=null; complete=false;
            commit.Text="Перевірити"; cancel.Text="Закрити";
            string folder=Paths.CleanInput(location.Text);
            string title="Папку вибрано вручну";
            string line=folder;
            if (lookup!=null && lookup.Matches.Exists(p=>Paths.IgnoreCase.Equals(folder,p))) title="Папку гри знайдено";
            if (folder.Length==0)
            {
                title=lookup==null?"Пошук гри":lookup.Matches.Count==1?"Виберіть папку гри":lookup.Status;
                line=lookup!=null && lookup.Matches.Count>0 ? "Виберіть потрібну папку зі списку або вкажіть шлях вручну." :
                    "Виберіть папку з файлом Citizen Sleeper 2.exe або натисніть «Знайти».";
                if(lookup!=null && lookup.Skipped>0) line+=" Деякі джерела недоступні.";
            }
            if(full.Checked && folder.Length>=3 && folder[1]==':' && (folder[2]=='\\' || folder[2]=='/'))
            {
                title="Папка BepInEx";
                line=Plan.DisplayFolder(folder,true);
            }
            string note=full.Checked ? (clean.Checked ?
                "Перед видаленням установник збереже резервні копії. Перевірте шлях до BepInEx і перелік файлів." :
                "Налаштування, кеш і журнал залишаться в папці BepInEx. Їх можна прибрати окремо й після попереднього видалення.") :
                "Закрийте гру. Зробіть окрему копію збережень.\r\nПід час перевірки файли гри не зміняться.";
            ShowInfo(title, line+"\r\n"+note,false);
        }
        void Busy(bool busy)
        {
            working=busy;
            UseWaitCursor=busy;
            clean.Enabled=full.Checked && !busy;
            actions.Enabled=location.Enabled=browse.Enabled=find.Enabled=commit.Enabled=cancel.Enabled=!busy;
        }
        void Run()
        {
            if(working) return;
            string folder=Paths.CleanInput(location.Text);
            if(String.IsNullOrWhiteSpace(folder))
            {
                ShowInfo("Потрібна папка гри","Виберіть папку зі списку, вставте шлях або натисніть «Вибрати…».",true);
                return;
            }
            string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            Mode requested=Mode.Install;
            int selected=0;
            foreach(ActionChoice choice in actions.Controls)
                if(choice.Checked) { requested=choice.Operation; selected++; }
            if(selected!=1)
            {
                ResetPreview();
                ShowInfo("Виберіть дію","Позначте один із трьох варіантів і натисніть «Перевірити».",true);
                return;
            }
            Plan preview=approved;
            bool eraseLocal=requested==Mode.Full && clean.Checked;
            if(preview!=null && preview.Action==Mode.Full && MessageBox.Show(this,
                preview.Confirmation,
                Title,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
            Busy(true);
            ShowInfo(preview==null?"Перевірка…":"Виконання…","Зачекайте й не запускайте гру.",false);
            BackgroundWorker task=new BackgroundWorker();
            task.DoWork+=delegate(object s,DoWorkEventArgs e)
            {
                Plan live=new Plan(pkg,folder,requested,local,eraseLocal);
                if(preview!=null)
                {
                    Package.Require(preview.Action==live.Action && preview.Fingerprint==live.Fingerprint,
                        "Вміст папки змінився. Повторіть перевірку.");
                    live.Apply();
                }
                e.Result=live;
            };
            task.RunWorkerCompleted+=delegate(object s,RunWorkerCompletedEventArgs e)
            {
                Busy(false); ResetPreview();
                if(e.Error!=null)
                {
                    ShowInfo("Операцію зупинено",e.Error.Message,true);
                    return;
                }
                Plan plan=(Plan)e.Result;
                if(preview==null)
                {
                    if(plan.Count>0)
                    {
                        approved=plan; cancel.Text="Назад";
                        commit.Text=plan.Action==Mode.Recover?"Відновити":plan.Action==Mode.Install?"Установити":
                            plan.LeftoversOnly?"Прибрати залишки":"Видалити";
                    }
                    ShowInfo(plan.Count>0?"Заплановані зміни    /    файлів "+plan.Count:"Перевірку завершено",plan.PreviewText,false);
                }
                else
                {
                    clean.Checked=false;
                    complete=true;
                    commit.Text="Готово";
                    string info=plan.Action==Mode.Install ? "Запустіть гру у Steam і виберіть «Українська» в меню мов." :
                        plan.Action==Mode.Recover ? "Файли відновлено. Для встановлення знову відкрийте програму." :
                        plan.RemovalResult;
                    ShowInfo("Готово",info+"\r\nЖурнал операції та резервні копії\r\n"+plan.DirectoryName,false);
                }
            };
            task.RunWorkerAsync();
        }
    }
}
