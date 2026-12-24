"""Fast compile check without starting Unity: runs Unity's own C# compiler on our assemblies, using the references
and defines of the last Unity build. Usage: python QA/v3/quick_compile.py   (needs one earlier Unity compile)"""
import glob, json, os, subprocess, sys, tempfile
from concurrent.futures import ThreadPoolExecutor
os.chdir(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
D = r'C:\Program Files\Unity\Hub\Editor\6000.6.12f1\Editor\Data\DotNetSdk'
CSC = glob.glob(D + r'\sdk\*\Roslyn\bincore\csc.dll')[0]
S = 'Assets/_Project/Scripts/'
ASM = [('BoothSaber', S, [S + 'MetaXR', S + 'Motion']), ('BoothSaber.MetaXR', S + 'MetaXR/Core', []), ('BoothSaber.MetaPlatform', S + 'MetaXR/Platform', []),
       ('BoothSaber.Motion', S + 'Motion', []), ('BoothSaber.Editor', 'Assets/_Project/Editor', []), ('BoothSaber.Tests.EditMode', 'Assets/_Project/Tests/EditMode', [])]
out = tempfile.mkdtemp(prefix='bs_csc_')
built = {}

def find(path):
    """A later Unity build may have cleaned the folder a reference points to: take the same assembly from elsewhere."""
    if os.path.exists(path): return path
    base = os.path.basename(path).replace('.ref.dll', '')
    for c in [f'Library/ScriptAssemblies/{base}.dll'] + sorted(glob.glob(f'Library/Bee/artifacts/*/{base}.ref.dll'), key=os.path.getmtime, reverse=True):
        if os.path.exists(c): return c
    return None

def compile_(job):
    name, root, skip = job
    rsps = sorted(glob.glob(f'Library/Bee/artifacts/*/{name}.rsp'), key=os.path.getmtime)
    if not rsps: # Unity has not compiled it yet: start from the main assembly's settings
        rsps = sorted(glob.glob('Library/Bee/artifacts/*/BoothSaber.rsp'), key=os.path.getmtime)
    lines, have = [], set()
    for l in open(rsps[-1], encoding='utf-8-sig').read().splitlines():
        b = l.strip().strip('"')
        if b.endswith('.cs') or l.startswith(('-out', '-refout', '-analyzer', '/analyzer', '-additionalfile', '/additionalfile')): continue
        if l.startswith(('-r:', '/reference:')):
            path = l.split(':', 1)[1].strip('"')
            f = os.path.basename(path).replace('.ref.dll', '.dll')
            path = built.get(f) or find(path)
            if not path: continue
            have.add(f)
            l = f'-r:"{path}"'
        lines.append(l)
    for a in glob.glob(root.rstrip('/') + '/*.asmdef'): # references added since the last Unity compile
        for ref in json.load(open(a, encoding='utf-8-sig'))['references']:
            f = ref + '.dll'
            path = built.get(f) or f'Library/ScriptAssemblies/{f}'
            if f not in have and os.path.exists(path): lines.append(f'-r:"{path}"')
    for dll in glob.glob('Assets/Plugins/*/Microsoft.*.dll'):
        if os.path.basename(dll) not in have: lines.append(f'-r:"{dll}"')
    dll = os.path.join(out, name + '.dll')
    for d, _, fs in os.walk(root):
        d = d.replace('\\', '/')
        if any(d.startswith(k) for k in skip): continue
        lines += [f'"{d}/{f}"' for f in fs if f.endswith('.cs')]
    rsp = os.path.join(out, name + '.rsp')
    open(rsp, 'w', encoding='utf-8').write('\n'.join(lines + [f'-out:"{dll}"']))
    r = subprocess.run([D + r'\dotnet.exe', CSC, '-nologo', '-noconfig', '@' + rsp], capture_output=True, text=True)
    errs = sorted({l for l in r.stdout.splitlines() if ': error ' in l})
    msg = [name + (' OK' if r.returncode == 0 else f' {len(errs)} errors')] + ['   ' + e for e in errs[:25]]
    if r.returncode and not errs: msg.append((r.stdout + r.stderr)[-600:])
    if r.returncode == 0: built[name + '.dll'] = dll
    print('\n'.join(msg), flush=True)
    return r.returncode

bad = compile_(ASM[0])
if not bad:
    with ThreadPoolExecutor(3) as pool: bad = max(pool.map(compile_, ASM[1:4]))   # these only need the main one
    if not bad:
        with ThreadPoolExecutor(2) as pool: bad = max(pool.map(compile_, ASM[4:]))
sys.exit(1 if bad else 0)
