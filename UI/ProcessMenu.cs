using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MemoryGuardApp
{

    internal sealed partial class MainForm
    {
        ContextMenuStrip processMenu;
        ProcessRow rightDown;
        bool endingProcesses;
        int highlighted=-1;
        internal ProcessRow RowAt(Point location)
        {
            float x=location.X/Zoom,y=location.Y/Zoom-Offset;
            if(x<24 || x>424)return null;
            int i=(int)Math.Floor((y-(Details?133:594))/(Details?39:28));
            return i>=0 && i<Math.Min(Details?10:6,Rows.Count)?Rows[i]:null;
        }
        void Highlight(ProcessRow row)
        {
            int index=row==null?-1:Rows.IndexOf(row);
            if(index==highlighted)return;
            highlighted=index;Invalidate();
        }
        public int Highlighted {get{return highlighted;}}
        internal ContextMenuStrip CreateProcessMenu(ProcessRow row)
        {
            var menu=new ContextMenuStrip{ShowImageMargin=false,RenderMode=ToolStripRenderMode.System};
            menu.Items.Add(row.Name.Replace("&","&&")+"   ·   "+GuardSession.Size(row.MB)).Enabled=false;
            menu.Items.Add(new ToolStripSeparator());
            var members=row.Members;
            if(Session.Demo && members.Length==0)
            {
                members=Enumerable.Range(0,row.Count).Select(i=>new ProcessEntry(row.Name,12000+i*4,
                    row.MB/row.Count+(i==0?row.MB%row.Count:0),0,@"C:\Preview\"+row.Name+".exe")).ToArray();
            }
            bool blocked=ProcessAction.Protected(Session.Engine,row.Name);
            if(blocked || members.Length==0 || Session.Mode==RunMode.Measure)
            {
                menu.Items.Add(blocked?"受保护的进程，不能结束":"当前不可操作").Enabled=false;
                return menu;
            }
            if(members.Length==1)
            {
                AddEndItem(menu.Items,"结束进程    PID "+members[0].Pid,members);
                return menu;
            }
            var pick=new ToolStripMenuItem("选择要结束的进程");
            menu.Items.Add(pick);
            var list=pick.DropDownItems;
            for(int i=0;i<members.Length;i++)
            {
                if(members.Length>12 && i%12==0)
                {
                    var page=new ToolStripMenuItem(string.Format("第 {0}–{1} 个",i+1,Math.Min(i+12,members.Length)));
                    pick.DropDownItems.Add(page);
                    list=page.DropDownItems;
                }
                var selected=members[i];
                AddEndItem(list,"PID "+selected.Pid+"    "+GuardSession.Size(selected.MB),new[]{selected});
            }
            menu.Items.Add(new ToolStripSeparator());
            var groups=members.Where(m=>!String.IsNullOrEmpty(m.ImagePath))
                .GroupBy(m=>m.ImagePath,StringComparer.Ordinal).ToArray();
            if(groups.Length==0)menu.Items.Add("关闭全部进程（无法核实路径）").Enabled=false;
            else if(groups.Length==1)
                AddEndItem(menu.Items,"关闭全部进程（"+groups[0].Count()+" 个）",groups[0].ToArray());
            else
            {
                var paths=new ToolStripMenuItem("关闭全部进程（按路径选择）");
                menu.Items.Add(paths);
                foreach(var group in groups)
                    AddEndItem(paths.DropDownItems,group.Count()+" 个    "+group.Key.Replace("&","&&"),group.ToArray());
            }
            int missing=members.Count(m=>String.IsNullOrEmpty(m.ImagePath));
            if(missing>0 && groups.Length>0)menu.Items.Add("跳过 "+missing+" 个无法核实的进程").Enabled=false;
            return menu;
        }
        void AddEndItem(ToolStripItemCollection items,string label,ProcessEntry[] targets)
        {
            var item=items.Add(label,null,delegate{EndProcesses(targets);});
            item.Enabled=!String.IsNullOrEmpty(targets[0].ImagePath);
            item.ToolTipText=item.Enabled?targets[0].ImagePath+"\n立即强制结束，未保存的内容可能丢失。":"无法核实进程路径";
        }
        void OpenProcessMenu(ProcessRow row,Point location)
        {
            if(row==null || endingProcesses || !Rows.Contains(row))return;
            if(processMenu!=null)processMenu.Dispose();
            processMenu=CreateProcessMenu(row);
            Highlight(row);
            processMenu.Closed+=delegate{if(!closing)Highlight(null);};
            processMenu.Show(this,location);
        }
        async void EndProcesses(ProcessEntry[] targets)
        {
            if(endingProcesses || closing || !Visible)return;
            if(Session.Mode!=RunMode.Live)
            {
                if(Session.Mode==RunMode.Preview)ShowProcessIssue("预览模式不会结束进程。");
                return;
            }
            endingProcesses=true;
            // Discard an in-flight ranking read that predates this click.
            version++;Loading=false;
            try
            {
                string issue=await Task.Run(()=>ProcessAction.End(Session.Engine,targets));
                if(issue!=null)ShowProcessIssue(issue);
            }
            catch(Exception){ShowProcessIssue("无法核实进程状态，请刷新排行。");}
            finally
            {
                endingProcesses=false;
                if(!closing && Visible)RefreshRows();
            }
        }
        void ShowProcessIssue(string text)
        {
            if(!closing && Visible && IsHandleCreated)
                tooltip.Show(text,this,(int)(32*Zoom),(int)((Details?132:592)*Zoom),3600);
        }
    }
}
