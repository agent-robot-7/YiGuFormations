using System;
using System.Linq;
using System.Collections.Generic;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace YiGuFormations
{
    public sealed partial class OrdersVM
    {
        // Motion, formation, facing and fire are independent channels. A
        // second command on a channel replaces that channel's pending order.
        private readonly Dictionary<int,OrderRowVM> staged=new Dictionary<int,OrderRowVM>();
        private bool remembered;
        [DataSourceProperty] public string Selection
        {
            get{return "已选 "+selection.Count+" 队   ·   "+selection.Sum(s=>s.Form.CountOfUnits)+" 人";}
        }
        [DataSourceProperty] public string SelectedList
        {
            get
            {
                if(selection.Count==0)return "点击左侧队伍可多选，翻页保留选择";
                var nums=SelectedNumbers;
                string list=String.Join("、",nums.Take(10).Select(v=>v.ToString()));
                if(list.Length>32)list=String.Join("、",nums.Take(3).Select(v=>v.ToString()))+"…";
                else if(nums.Length>10)list+="…";
                int hidden=selection.Count(s=>!Squads.Any(r=>r.Value==s));
                return (remembered?"已预选  ":"队号  ")+list+(hidden>0?"   含页外 "+hidden+" 队":"");
            }
        }
        [DataSourceProperty] public bool IsCombo {get{return combo;}}
        [DataSourceProperty] public string ModeLabel {get{return combo?"切回直发    T":"组合军令    T";}}
        [DataSourceProperty] public string QueueText
        {
            get
            {
                if(!combo)return "点击军令立即执行    ·    可按键帽上的字母下令";
                if(staged.Count==0)return "组合军令    ·    同类命令只保留最后一项";
                return String.Join("  +  ",staged.OrderBy(x=>x.Key).Select(x=>x.Value.Title));
            }
        }
        [DataSourceProperty] public bool CanSend {get{return combo && staged.Count>0 && selection.Count>0;}}
        private void SetupCommands()
        {
            Tile(First,0,"Q","跟随我","随主将移动");
            Tile(First,0,"W","冲锋","追击敌军");
            Tile(First,0,"E","原地停止","停止前进");
            Tile(First,0,"R","移至准星","开面板前瞄准");
            Tile(Second,0,"A","向敌推进","保持队形接近");
            Tile(Second,0,"S","后退","与敌军拉开距离");
            Tile(Second,2,"D","面向敌人","自动调整朝向");
            Tile(Second,0,"F","移至我的位置","抵达后停下");
            Tile(Third,1,"Z","横队","排成横列");
            Tile(Third,1,"X","盾墙","举盾防守");
            Tile(Third,1,"C","疏散","拉开间距");
            Tile(Third,1,"V","方阵","四面防守");
            Tile(Fourth,1,"B","圆阵","环形列阵");
            Tile(Fourth,3,"G","自由射击","允许远射");
            Tile(Fourth,3,"H","停止射击","节约箭矢");
            Tile(Fourth,4,"→","并回原版队","选择第 1 至 8 队");
        }
        private void Tile(MBBindingList<OrderRowVM> rows,int channel,string key,string title,string detail)
        {
            var r=new OrderRowVM(channel,title,detail,"",null,ChooseOrder,true,key);
            Commands.Add(r);rows.Add(r);
        }
        public void ExecuteOrders()
        {
            if(!command)remembered=selection.Count>0;
            ChangeMode(true,false);
            int first=active.FindIndex(s=>selection.Contains(s));
            ShowSquads(first<0?0:first/8);
        }
        private void ShowSquads(int index)
        {
            var q=query.Trim();
            results=q==""?active:active.Where(s=>Has(s.Label,q)||Has(s.Number.ToString(),q)||Has("第"+s.Number+"队",q)).ToList();
            orderPage=Math.Max(0,Math.Min(index,Last(results.Count,8)));
            Squads.Clear();
            foreach(var s in results.Skip(8*orderPage).Take(8))
            {
                bool ok=battle.CanOrder(s);
                string label=String.IsNullOrEmpty(s.Label)?"部队":s.Label;
                var row=new OrderRowVM(s.Number,"第 "+s.Number+" 队",ok?s.OrderText:"不可指挥",s.Form.CountOfUnits+" 人",
                    s,Toggle,ok,(Squads.Count+1).ToString(),Art(s.TroopId),label);
                Squads.Add(row);
            }
            Notify("NoSquads","SquadHint","PageText");
            SelectionChanged();
        }
        private void Toggle(OrderRowVM row)
        {
            var s=(Squad)row.Value;
            // The first explicit choice replaces the restored selection.
            // Further clicks add or remove squads, including on other pages.
            if(remembered)selection.Clear();
            remembered=false;
            if(!selection.Add(s))selection.Remove(s);
            SelectionChanged();
        }
        private void SelectionChanged()
        {
            foreach(var row in Squads)row.Active=selection.Contains((Squad)row.Value);
            Notify("Selection","SelectedList","CanSend");Review();Hint("");
        }
        public void ExecuteClear(){selection.Clear();remembered=false;SelectionChanged();}
        public void ExecutePage()
        {
            remembered=false;
            foreach(var r in Squads)if(r.Enabled)selection.Add((Squad)r.Value);
            SelectionChanged();
        }
        public void ExecuteEvery()
        {
            remembered=false;
            foreach(var s in active.Where(battle.CanOrder))selection.Add(s);
            SelectionChanged();
        }
        private void ChooseOrder(OrderRowVM row)
        {
            if(!command || merge || finished)return;
            if(selection.Count==0){Hint("尚未选队。请先点左边的队伍，或按本页行号 1–8。");return;}
            if(row.Number==4)
            {
                if(combo&&staged.Count>0){Hint("请先发出组合军令，或切回直接下令后再归队。");return;}
                ChangeMode(true,true);ShowSquads(orderPage);ShowTargets();return;
            }
            if(!combo){Dispatch(new[]{row.Title});return;}
            OrderRowVM old;
            if(staged.TryGetValue(row.Number,out old))old.Active=false;
            if(old==row)staged.Remove(row.Number);
            else{row.Active=true;staged[row.Number]=row;}
            Notify("QueueText","CanSend");
        }
        public void ExecuteCombo()
        {
            combo=!combo;
            foreach(var item in staged.Values)item.Active=false;
            staged.Clear();Notify("IsCombo","ModeLabel","CanSend","QueueText");Hint("");
        }
        public void ExecuteDispatch()
        {
            if(CanSend && !merge && command)Dispatch(staged.OrderBy(x=>x.Key).Select(x=>x.Value.Title).ToArray());
        }
        private void Dispatch(string[] commands)
        {
            var list=selection.OrderBy(s=>s.Number).ToList();
            Send(menu=>menu.CommandPanel(list,commands,null));
        }
        public void Scroll(float x,float y,bool forward)
        {
            if(y<160 || y>910 || x<20 || x>1700)return;
            if(!command&&x<433){if(forward)ExecuteSourceNext();else ExecuteSourceBack();return;}
            if(x<(command?725:1070)){if(forward)ExecuteNext();else ExecutePrevious();}
        }
        private int focus,index;
        private void ResetFocus(){focus=command?0:1;index=0;ClearFocus();}
        private void ClearFocus()
        {
            foreach(var set in new[]{Squads,Sources,Troops,Targets,Commands})
                foreach(var r in set)r.Focused=false;
        }
        private MBBindingList<OrderRowVM> FocusRows()
        {
            if(command)return focus==0?Squads:merge?Targets:Commands;
            return focus==0?Sources:focus==1?Troops:Targets;
        }
        private void MarkFocus()
        {
            ClearFocus();var rows=FocusRows();
            index=Math.Min(Math.Max(0,index),Math.Max(0,rows.Count-1));
            if(rows.Count!=0)rows[index].Focused=true;
        }
        public void Key(string key)
        {
            if(finished)return;
            if(key=="M"){if(command)ExecuteSplit();else ExecuteClose();return;}
            if(key=="N"){if(!command||merge)ExecuteOrders();else ExecuteClose();return;}
            if(key=="T" && command&&!merge){ExecuteCombo();return;}
            if(key=="D0" && command){ExecuteEvery();return;}
            if(key=="BackSpace" && command){ExecuteClear();return;}
            if(command)
            {
                if(key.Length==2&&key[0]=='D'&&key[1]>='1'&&key[1]<='8')
                {
                    int i=key[1]-'1';if(i<Squads.Count)Squads[i].ExecuteChoose();
                    return;
                }
                if(!merge && key.Length==1)
                {
                    var r=Commands.FirstOrDefault(x=>x.Key==key);
                    if(r!=null)r.ExecuteChoose();
                    return;
                }
            }
            if(key=="Enter"||key=="NumpadEnter")
            {
                if(!command||merge)ExecuteSubmit();
                else if(combo)ExecuteDispatch();
                else if(focus==1)Commands[index].ExecuteChoose();
                return;
            }
            if(key=="Space")
            {
                var rows=FocusRows();
                if(index<rows.Count)rows[index].ExecuteChoose();
                if(!finished)MarkFocus();
                return;
            }
            if(key=="PageUp"||key=="PageDown")
            {
                if(!command&&focus==0){if(key=="PageUp")ExecuteSourceBack();else ExecuteSourceNext();}
                else if(key=="PageUp")ExecutePrevious();else ExecuteNext();
                index=0;MarkFocus();return;
            }
            bool grid=command?focus==1:focus==2;
            if(key=="Tab"){focus=(focus+1)%(command?2:3);index=0;}
            else if(key=="Up")index-=grid?4:1;
            else if(key=="Down")index+=grid?4:1;
            else if(key=="Left"||key=="Right")
            {
                int step=key=="Left"?-1:1;
                if(grid&&(step>0||index%4!=0))index+=step;
                else {focus=Math.Max(0,Math.Min(command?1:2,focus+step));index=0;}
            }
            else return;
            MarkFocus();
        }
    }
}
