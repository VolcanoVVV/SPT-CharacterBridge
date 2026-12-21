"""UEAnim to standalone SPT 4.1.6 action packs. No live install or audio discovery."""
import argparse, hashlib, json, os, re, shutil, subprocess, sys, tempfile, wave, zipfile
from pathlib import Path
HERE = Path(__file__).resolve().parent
OUT = HERE / 'Output'
# Existing 0.8.2 bundles name the spare part of the animation, not the anchor.
FITS={'自动匹配':'auto','对齐动画开头':'tail','对齐动画结尾':'head','整段调速':'scale','严格校验':'strict'}
ANCHORS={'auto':'auto','start':'tail','end':'head'}
HINTS={
    'auto':'自动比较接缝，适合不确定起手或收尾的动作。',
    'tail':'Loop 第一拍对齐动画首帧。动作较长时，末尾多出的部分不循环。',
    'head':'Loop 末尾对齐动画尾帧。多出的起手只播一次，没有 Intro 时起手静音。',
    'scale':'完整保留动作，调整动画速度以配合 Loop。音频保持原速。',
    'strict':'Loop 须覆盖整数轮动作，允许误差 25 毫秒。'
}
def load(p):
    return p.read_text(encoding='utf-8-sig')
def save(p, obj):
    p.write_text(json.dumps(obj,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
def settings():
    cfg=json.loads(load(HERE/'settings.json'))
    return {k:(HERE / Path(os.environ.get('CB_'+k.upper()) or os.path.expandvars(v)).expanduser()).resolve()
            for k,v in cfg.items()}
def check_slug(slug):
    if not re.fullmatch('[a-z0-9][a-z0-9_-]{0,23}',slug) or re.fullmatch('con|prn|aux|nul|com[1-9]|lpt[1-9]',slug):
        raise ValueError('包名为 1–24 位小写英文、数字、短横线或下划线，首位用字母或数字，避开设备名。')
    if (OUT/slug).exists():
        raise ValueError('已有同名输出，已保留旧包。请更换包名，或先把旧目录移出 Output。')
def occupied():
    # Reserve local legacy entries and the sample pack. Other installations may differ.
    used={1,2,3,4,101}
    for p in [OUT/'Emotes.json',*OUT.glob('*/Sources/Emotes.json')]:
        if p.is_file():
            used.update(int(e['id']) for e in json.loads(load(p))['items'])
    return used
def next_id(used):
    return next((n for n in range(10,255) if n not in used),0)
def entry(file,used):
    ident=next_id(used)
    if not ident:
        raise ValueError('自动编号已用完，请检查 Output 下的动作库。')
    used.add(ident)
    file=Path(file).resolve()
    return dict(file=str(file),title=file.stem,id=ident,audio='',intro='',fit='自动匹配',loop='AUTO',phase=0)
def validate(rows,slug,cfg,authorized,private_idle=False):
    check_slug(slug)
    if not rows: raise ValueError('请先选择 .ueanim 文件。')
    for p in [cfg['model'],cfg['profile'],cfg['blender'],cfg['unity'],cfg['game']/ 'SPT_Runtime/SPTarkov.Server.Core.dll',HERE/'Builder.zip']:
        if not p.is_file(): raise FileNotFoundError(f'找不到 {p}，请检查 settings.json。')
    if not shutil.which('dotnet'): raise ValueError('请安装 .NET 10 SDK。')
    used=occupied()
    if private_idle: used.discard(2)
    items=[]
    for original in rows:
        row=original.copy()
        p=Path(row['file'])
        if p.suffix.lower()!='.ueanim' or not p.is_file(): raise ValueError(f'无效动作文件 {p}')
        title=row['title'].strip()
        if not title or len(title)>60 or any(ord(c)<32 for c in title):
            raise ValueError('请填写 1–60 字的动作显示名。')
        try: n=int(row['id']); phase=int(row['phase'])
        except ValueError: raise ValueError(f'「{title}」的编号和偏移帧必须为整数。')
        if n in used or not 1<=n<=254:
            raise ValueError(f'动作编号 {n} 已占用或越界。1–4 和 101 预留，建议从 10 起选空号。')
        used.add(n)
        if row['loop'] not in ('AUTO','LOOP','ONCE') or abs(phase)>7201:
            raise ValueError('请确认循环模式和偏移帧（±7201 以内）。')
        fit=FITS.get(row['fit'],row['fit'])
        if fit not in FITS.values(): raise ValueError('未知的时间匹配方式。')
        if row['intro'] and not row['audio']: raise ValueError(f'「{title}」已选 Intro，请同时选择 Loop。')
        if row['intro'] and Path(row['intro'])==Path(row['audio']): raise ValueError('Intro 和 Loop 请选择不同文件。')
        for kind in ('audio','intro'):
            if not row[kind]: continue
            if not authorized: raise ValueError('请确认所选音频可随联机动作包分发。')
            a=Path(row[kind])
            if not a.is_file() or a.suffix.lower() not in ('.wav','.ogg'):
                raise ValueError('请选择有效 WAV 或 OGG。')
        row.update(title=title,id=n,phase=phase,fit=fit,clip=f'cb_{slug}_{n}')
        items.append(row)
    return items
def run(args,logfile,folder):
    with logfile.open('wb') as stream:
        p=subprocess.run([str(v) for v in args],cwd=folder,stdout=stream,stderr=subprocess.STDOUT,
                         creationflags=getattr(subprocess,'CREATE_NO_WINDOW',0))
    if p.returncode:
        data=logfile.read_bytes()
        try: text=data.decode('utf8')
        except UnicodeDecodeError: text=data.decode('gb18030',errors='replace')
        raise RuntimeError(text.strip()[-500:]+'\n日志 '+str(logfile))
def preflight(a,seconds,title):
    # Unity verifies the decoded sample count for both formats during Library.Read.
    if a.suffix.lower()!='.wav': return
    try:
        with wave.open(str(a),'rb') as f: length=f.getnframes()/f.getframerate()
    except (EOFError,wave.Error): return
    check_period(length,seconds,title)
def check_period(length,seconds,title):
    count=max(1,round(length/seconds))
    if abs(length-count*seconds)>.025:
        raise ValueError(f'「{title}」动作一轮 {seconds:.6f} 秒，音频 {length:.6f} 秒。'
                         f'请选完整的整数轮，最近为 {count} 轮 {count*seconds:.6f} 秒，允许相差 25 毫秒。')
def publish(archive,dest,slug):
    name='CB-Actions-'+slug
    prefix='SPT_Runtime/user/mods/'+name+'/'
    key='characterbridge/actions/cb-actions-'+slug+'.bundle'
    # Standalone distributions carry the notices in Builder.zip. For an older
    # builder in the source tree, obtain them from the maintained SDK.
    prefix_nc='CharacterBridge-Licenses/'
    index=prefix_nc+'SHA256SUMS.txt'
    with zipfile.ZipFile(HERE/'Builder.zip') as builder:
        if index in builder.namelist():
            data=builder.read(index)
            if hashlib.sha256(data).hexdigest().upper()!='F4AD07CFD7C1758D0651653D65C930F90D86C89F7D3B4E2686DD76F933DAE9CB':
                raise ValueError('Builder license manifest')
            notices={index:data}
            for line in data.decode('ascii').splitlines():
                path=prefix_nc+line[66:]
                raw=builder.read(path)
                if hashlib.sha256(raw).hexdigest()!=line[:64]:raise ValueError(path)
                notices[path]=raw
        else:
            sdk=HERE.parents[1]
            if (sdk/'AuthorKit/Source').is_dir():sdk=sdk/'AuthorKit/Source'
            if not (sdk/'Tools/cb_licenses.py').is_file():
                raise ValueError('Please rebuild Builder.zip with make_builder.py')
            sys.path.insert(0,str(sdk/'Tools'))
            import cb_licenses
            notices=cb_licenses.entries()
    with zipfile.ZipFile(archive) as z, zipfile.ZipFile(dest/archive.name,'w',zipfile.ZIP_DEFLATED,compresslevel=2) as result:
        entries={}
        for n in z.namelist():
            path=n.replace('\\','/')
            if path.endswith('/'):continue
            if path in entries:raise ValueError('Duplicate entry '+path)
            entries[path]=n
        incoming={k for k in entries if k.startswith(prefix_nc)}
        if incoming and (incoming!=set(notices) or any(z.read(entries[k])!=notices[k] for k in incoming)):
            raise ValueError('Action package license mismatch')
        for path in incoming:del entries[path]
        if set(entries)!={prefix+name+'.dll',prefix+'bundles.json',prefix+'bundles/'+key}:
            raise ValueError('动作包目录不完整。')
        for path,data in notices.items():
            target=dest/path
            target.parent.mkdir(exist_ok=True,parents=True)
            target.write_bytes(data)
            result.writestr(path,data)
        for path,n in entries.items():
            data=z.read(n)
            if not data: raise ValueError('空文件 '+path)
            if path.endswith('.json') and json.loads(data)['manifest'][0]['key']!=key:
                raise ValueError('服务端清单与 bundle 不匹配。')
            target=dest/path
            target.parent.mkdir(exist_ok=True,parents=True)
            target.write_bytes(data)
            result.writestr(path,data)
    with zipfile.ZipFile(dest/archive.name) as check:
        if check.testzip() or any(check.read(k)!=v for k,v in notices.items()):raise ValueError('Action release verification')
def build(rows,slug,private_idle,in_place,authorized,notify=print):
    cfg=settings()
    rows=validate(rows,slug,cfg,authorized,private_idle)
    OUT.mkdir(exist_ok=True)
    payload=HERE/'Builder.zip'
    cache=HERE/'.cb'/hashlib.sha256(payload.read_bytes()).hexdigest()[:8]
    cache.mkdir(parents=True,exist_ok=True)
    import msvcrt
    with (cache/'run.lock').open('a+b') as lock:
        lock.seek(0)
        try: msvcrt.locking(lock.fileno(),msvcrt.LK_NBLCK,1)
        except OSError: raise RuntimeError('本工具正在构建另一个包，请等它完成。')
        rows=validate(rows,slug,cfg,authorized,private_idle)
        if not (cache/'ready').exists():
            with zipfile.ZipFile(payload) as z: z.extractall(cache)
            (cache/'ready').touch()
        logs=cache/'Logs'/slug
        logs.mkdir(parents=True,exist_ok=True)
        src=cache/'ActionPacks'/slug
        src.parent.mkdir(exist_ok=True)
        if src.exists(): raise ValueError(f'发现未结束的任务，请检查 {src} 或改用新包名。')
        src.mkdir()
        try:
            notify('1/3   Blender 正在转换身体和表情轨道…')
            job=logs/'jobs.json'
            save(job,dict(items=rows,profile=str(cfg['profile']),in_place=in_place,out=str(src)))
            run([cfg['blender'],'-b','--factory-startup','-noaudio','--disable-autoexec',cfg['model'],
                 '--python-exit-code','1','-P',HERE/'bake_pack.py','--',job],logs/'blender.log',HERE)
            catalog=json.loads(load(src/'Emotes.json'))
            if private_idle:
                for item in catalog['items']:
                    item.update(characterIdle=True,icon='idle')
            if not any(item.get('characterIdle') for item in catalog['items']):
                catalog['profile']='*'
            info=[]
            for row in rows:
                item=next(x for x in catalog['items'] if x['id']==row['id'])
                report=json.loads(load(src/(row['clip']+'.report.json')))
                sec=report['duration']
                if row['audio']:
                    item['fit']=row['fit']
                    info.append('音乐对齐   '+next(k for k,v in FITS.items() if v==row['fit'])+'   '+row['title'])
                    if row['fit']=='strict': preflight(Path(row['audio']),sec,row['title'])
                    (src/'Audio').mkdir(exist_ok=True)
                    for kind in ('audio','intro'):
                        if not row[kind]: continue
                        a=Path(row[kind])
                        item[kind]=row['clip']+('_Intro' if kind=='intro' else '_Loop')+a.suffix.lower()
                        shutil.copyfile(a,src/'Audio'/item[kind])
                info.append(f"{item['id']}   {item['name']}   {sec:.6f} s   "+item.get('audio','无声')+('   Intro '+item['intro'] if item.get('intro') else ''))
                for warning in report.get('warnings',[]): info.append('    提示   '+str(warning))
            save(src/'Emotes.json',catalog)
            notify('2/3   Unity 正在打包并复读校验，首次导入会稍久…')
            book=cache/'Build/Books'/slug
            try:
                run(['powershell.exe','-NoProfile','-NonInteractive','-File',cache/'Tools/New-ActionPack.ps1',
                     '-Pack',slug,'-GameDir',cfg['game'],'-Editor',cfg['unity']],logs/'build.log',cache)
            except RuntimeError as exc:
                logfile=book/'book.log'
                if logfile.exists():
                    log=logfile.read_text(encoding='utf8',errors='replace')
                    if 'Audio loop must cover' in log: raise ValueError('音频长度须为动作周期的整数倍，误差不超过 25 毫秒。\n'+'\n'.join(info)+'\n'+str(logfile))
                    raise RuntimeError(str(exc)+'\nUnity 日志 '+str(logfile)) from exc
                raise
            for line in (book/'book.log').read_text(encoding='utf8',errors='replace').splitlines():
                if line.startswith('CB TIMING '): info.append('实际时间轴   '+line[10:])
            notify('3/3   正在校验服务端清单和安装目录…')
            with tempfile.TemporaryDirectory(dir=cache) as tmp:
                dest=Path(tmp)/'release'
                dest.mkdir()
                publish(book/('CB-Actions-'+slug+'.zip'),dest,slug)
                shutil.copytree(src,dest/'Sources')
                (dest/'安装说明.txt').write_text('退出服务端，把 SPT_Runtime 合并到服务端游戏根目录。重启两端，按住 N 点 R 查看仓库。\n'
                    +'分享时只需要同目录的 ZIP。请保留 Sources 以便核对编号。\n角色 '+catalog['profile']+'\n'+'\n'.join(info)+'\n',encoding='utf-8-sig')
                dest.rename(OUT/slug)
            return OUT/slug
        finally:
            # Only the new job directory created above is temporary.
            shutil.rmtree(src)

def duration(file):
    # Load the data-only reader without importing the Blender add-on.
    import importlib.util
    spec=importlib.util.spec_from_file_location('cb_reader',HERE/'cb_ueanim/reader.py')
    reader=importlib.util.module_from_spec(spec)
    spec.loader.exec_module(reader)
    _,n,hz,_,_=reader.read(file)
    rate=hz*(n-1)/n
    fps=next((v for v in (24,25,30,48,50,60,90,120) if abs(rate-v)<.005),hz)
    return (n-1)/fps

def gui(paths,smoke=False):
    import tkinter as tk
    from tkinter import ttk,filedialog,messagebox
    from datetime import datetime
    import threading,queue
    root=tk.Tk()
    root.title('CharacterBridge   /   动作包制作器     ·     SPT 4.1.6')
    if smoke: root.withdraw()
    root.minsize(870,620)
    root.geometry('980x675')
    root.option_add('*Font','{Microsoft YaHei UI} 10')
    style=ttk.Style()
    style.configure('Treeview',rowheight=29,font=('Microsoft YaHei UI',10))
    style.configure('Title.TLabel',font=('Microsoft YaHei UI',16,'bold'),foreground='#144065')
    style.configure('Muted.TLabel',foreground='#48617a')
    area=ttk.Frame(root,padding=18)
    area.pack(fill='both',expand=True)
    def line(**kw):
        f=ttk.Frame(area)
        f.pack(fill='x',pady=5,**kw)
        return f
    def button(box,text,fn):
        b=ttk.Button(box,text=text,command=fn)
        b.pack(side='left',padx=(0,7))
        return b
    def label(box,text,style='TLabel'):
        ttk.Label(box,text=text,style=style).pack(side='left',padx=(0,9))
    top=line()
    label(top,'动作包制作器','Title.TLabel')
    label(top,'UEAnim   →   SPT_Runtime','Muted.TLabel')
    packname=tk.StringVar(value=datetime.now().strftime('moves-%y%m%d-%H%M%S'))
    ttk.Entry(top,textvariable=packname,width=26).pack(side='right')
    ttk.Label(top,text='包名（英文或数字）  ').pack(side='right')
    rows=[]
    idx=None
    busy=False
    messages=queue.Queue()
    var={k:tk.StringVar() for k in ('id','title','loop','phase','audio','intro','fit')}
    private_idle=tk.BooleanVar()
    in_place=tk.BooleanVar(value=True)
    allow=tk.BooleanVar()
    status=tk.StringVar(value='添加一个或多个动作，选中行后可修改下方的名称和音乐。')
    def values(r):
        return r['id'],r['title'],r['length'],('Intro + Loop' if r['intro'] and r['audio'] else '缺 Loop' if r['intro'] else 'Loop' if r['audio'] else '无声'),Path(r['file']).name
    def edit(*_):
        if idx is None or busy: return
        rows[idx].update({k:v.get() for k,v in var.items()})
        table.item(str(idx),values=values(rows[idx]))
    def select(*_):
        nonlocal idx
        if busy: return
        selection=table.selection()
        i=int(selection[0]) if selection else None
        if i==idx: return
        idx=None
        for k,v in var.items(): v.set(rows[i][k] if i is not None else '')
        idx=i
    def refresh(i):
        nonlocal idx
        idx=None
        table.delete(*table.get_children())
        for j,r in enumerate(rows): table.insert('','end',iid=str(j),values=values(r))
        if rows:
            item=str(min(i,len(rows)-1))
            table.selection_set(item)
            table.see(item)
            select()
        else:
            for v in var.values(): v.set('')
    def reset():
        if busy: return
        if rows and not messagebox.askyesno('新建动作包','清空当前列表？已生成的文件不受影响。'): return
        rows.clear()
        refresh(0)
        allow.set(False)
        packname.set(datetime.now().strftime('moves-%y%m%d-%H%M%S'))
        status.set('请选择新动作。')
    def add(files=None):
        if busy: return
        files=files or filedialog.askopenfilenames(title='选择身体动画文件',filetypes=[('UEAnim','*.ueanim')])
        if not files: return
        first=len(rows)
        try:
            used=occupied()|{int(r['id']) for r in rows}
            for p in files:
                row=entry(p,used)
                try: row['length']=f'{duration(p):.6f} s'
                except Exception: row['length']='构建时检查'
                rows.append(row)
        except Exception as e: messagebox.showerror('添加失败',str(e))
        refresh(first)
    def remove():
        if idx is not None and not busy:
            i=idx
            rows.pop(i)
            refresh(i)
    def choose(kind):
        if idx is None or busy: return
        s=filedialog.askopenfilename(title='选择可随包分发的 '+('Intro' if kind=='intro' else 'Loop'),filetypes=[('WAV / OGG','*.wav *.ogg')])
        if s:
            var[kind].set(s)
            allow.set(False)
    bar=line()
    button(bar,'＋ 添加动作',add)
    button(bar,'移除选中',remove)
    button(bar,'新建包',reset)
    label(bar,'每行一个动作，音乐留空时无声。','Muted.TLabel')
    grid=ttk.Frame(area)
    grid.pack(fill='both',expand=True,pady=5)
    columns=('编号','动作显示名','原动作时长','配音','源文件')
    table=ttk.Treeview(grid,columns=columns,show='headings',height=6,selectmode='browse')
    for k,w in zip(columns,[52,235,132,117,255]):
        table.heading(k,text=k,anchor='w')
        table.column(k,width=w,minwidth=40)
    scroll=ttk.Scrollbar(grid,command=table.yview)
    table.configure(yscrollcommand=scroll.set)
    scroll.pack(side='right',fill='y')
    table.pack(fill='both',expand=True)
    table.bind('<<TreeviewSelect>>',select)
    for v in var.values(): v.trace_add('write',edit)
    controls=line()
    label(controls,'显示名')
    ttk.Entry(controls,textvariable=var['title'],width=25).pack(side='left',fill='x',expand=True,padx=(0,12))
    label(controls,'编号')
    ttk.Entry(controls,textvariable=var['id'],width=5).pack(side='left',padx=(0,12))
    label(controls,'首尾处理')
    ttk.Combobox(controls,values=['AUTO','LOOP','ONCE'],state='readonly',width=7,textvariable=var['loop']).pack(side='left',padx=(0,12))
    label(controls,'偏移帧')
    ttk.Entry(controls,width=6,textvariable=var['phase']).pack(side='left')
    timing=line()
    label(timing,'音乐对齐')
    anchors={}
    for name in FITS:
        anchors[name]=ttk.Radiobutton(timing,text=name,value=name,variable=var['fit'])
        anchors[name].pack(side='left',padx=(0,18))
    tip=tk.StringVar(value=HINTS['auto'])
    def explain(*_):
        tip.set(HINTS[FITS.get(var['fit'].get(),'auto')])
    var['fit'].trace_add('write',explain)
    ttk.Label(area,textvariable=tip,style='Muted.TLabel').pack(anchor='w',pady=(0,4))
    for key,text in [('intro','Intro   起手（可选）'),('audio','Loop   循环音频')]:
        sound=line()
        ttk.Button(sound,text=text,width=21,command=lambda k=key:choose(k)).pack(side='left',padx=(0,7))
        button(sound,'清空',lambda k=key:var[k].set(''))
        ttk.Entry(sound,textvariable=var[key],state='readonly').pack(side='left',fill='x',expand=True)
    flags=line()
    for v,s in [(in_place,'原地播放（保留上下位移）'),(private_idle,'本包全为角色专属待机'),(allow,'我有权使用并随联机动作包分发所选音频')]:
        ttk.Checkbutton(flags,text=s,variable=v).pack(side='left',padx=(0,15))
    ttk.Separator(area).pack(fill='x',pady=8)
    bottom=line()
    def finish():
        nonlocal busy
        try: kind,value=messages.get_nowait()
        except queue.Empty:
            root.after(100,finish)
            return
        if kind=='progress':
            status.set(value)
            root.after(100,finish)
            return
        busy=False
        root.attributes('-disabled',False)
        select()
        if kind=='error':
            status.set('构建失败，已有成品未覆盖。')
            messagebox.showerror('构建失败',value,parent=root)
        else:
            status.set('构建成功。把 SPT_Runtime 合并到服务端游戏根目录。')
            os.startfile(str(value))
    def start():
        nonlocal busy
        if busy: return
        args=([r.copy() for r in rows],packname.get().strip(),private_idle.get(),in_place.get(),allow.get())
        try: validate(args[0],args[1],settings(),args[4],args[2])
        except Exception as e:
            messagebox.showerror('请检查设置',str(e))
            return
        busy=True
        root.attributes('-disabled',True)
        status.set('准备构建…')
        def worker():
            try: messages.put(('done',build(*args,notify=lambda x:messages.put(('progress',x)))))
            except Exception as e: messages.put(('error',str(e)))
        threading.Thread(target=worker).start()
        root.after(100,finish)
    button(bottom,'生成 SPT 动作包',start)
    button(bottom,'打开输出目录',lambda:(OUT.mkdir(exist_ok=True),os.startfile(str(OUT))))
    ttk.Label(bottom,textvariable=status,style='Muted.TLabel',wraplength=500).pack(side='left')
    if paths: add(paths)
    if smoke:
        root.update()
        anchors['对齐动画开头'].invoke()
        assert FITS[rows[0]['fit']]=='tail' and '首帧' in tip.get()
        var['title'].set('中文显示名')
        assert rows[0]['title']=='中文显示名'
        table.selection_set('1')
        root.update()
        assert var['title'].get()==rows[1]['title'] and rows[0]['title']=='中文显示名'
        anchors['对齐动画结尾'].invoke()
        assert FITS[rows[1]['fit']]=='head' and '尾帧' in tip.get()
        assert FITS[rows[0]['fit']]=='tail'
        remove()
        root.update()
        assert len(rows)==1 and idx==0
        root.destroy()
        return
    root.mainloop()

def main():
    p=argparse.ArgumentParser(description='CharacterBridge 动作包制作器')
    p.add_argument('source',nargs='*')
    p.add_argument('--build',action='store_true',help='无界面构建')
    p.add_argument('--pack',help='动作包英文标识')
    p.add_argument('--title',help='轮盘显示名')
    p.add_argument('--id',type=int)
    p.add_argument('--audio',help='自有或已授权的 WAV/OGG 路径')
    p.add_argument('--intro',help='可选的起手 WAV/OGG，只播放一次')
    mode=p.add_mutually_exclusive_group()
    mode.add_argument('--fit',choices=list(FITS.values()),default='auto')
    mode.add_argument('--align',choices=list(ANCHORS),help='Loop 对齐方式，start 对齐首帧，end 对齐尾帧')
    p.add_argument('--audio-authorized',action='store_true',help='确认有权随包分发音频')
    p.add_argument('--loop',choices=['AUTO','LOOP','ONCE'],default='AUTO')
    p.add_argument('--phase',type=int,default=0)
    scope=p.add_mutually_exclusive_group()
    scope.add_argument('--shared',action='store_true',help='普通动作默认共享，兼容旧命令')
    scope.add_argument('--idle',action='store_true',help='整个包为当前角色专属待机')
    p.add_argument('--travel',action='store_true',help='同时保留水平展示位移')
    a=p.parse_args()
    if not a.build and not a.pack:
        if any(x.startswith('--') for x in sys.argv[1:]): p.error('命令行构建需要 --pack 包名。')
        return gui(a.source)
    if not a.pack or not a.source: p.error('需要 --pack 包名和至少一个 .ueanim。')
    if len(a.source)>1 and (a.title or a.id is not None or a.audio or a.intro): p.error('批量逐项设置请通过图形界面。')
    used=occupied()
    rows=[entry(f,used) for f in a.source]
    for row in rows:
        row.update(loop=a.loop,phase=a.phase,fit=ANCHORS.get(a.align,a.fit))
        if a.intro: row['intro']=str(Path(a.intro).resolve())
        if a.id is not None: row['id']=a.id
        if a.title: row['title']=a.title
        if a.audio: row['audio']=str(Path(a.audio).resolve())
    print(build(rows,a.pack,a.idle,not a.travel,a.audio_authorized))
if __name__=='__main__':
    try: main()
    except Exception as e:
        print('构建失败',e,file=sys.stderr)
        sys.exit(1)
