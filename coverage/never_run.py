"""never_run.py [file] : which lines of the engine have never run, adding up all the runs so far. With no arguments, the list of files; with a file, its lines.
How to: 1) make a copy of the project, with Passed.txt placed in Burroughs.Formats/Passed.cs; 2) dotnet build viewer; 3) coverage BIN_FOLDER list.txt, which puts a mark on every line;
4) play with COVERAGE=name.bin in the environment (every twenty seconds it writes what it has seen); 5) run this. COVERAGE_IN: the folder with list.txt and the .bin files; PROJECT: the folder of the copy."""
import os
C, V = os.environ.get('COVERAGE_IN', '.'), os.path.abspath(os.environ.get('PROJECT', '.')).replace('\\', '/')
import sys,glob,collections
seen=[open(f,'rb').read() for f in glob.glob(C + '/*.bin')]
hit=bytearray(200000)
for s in seen:
    for i,b in enumerate(s):
        if b: hit[i]=1
tot=collections.Counter();ok=collections.Counter();lines=collections.defaultdict(set)
meth=collections.defaultdict(lambda:[0,0])
for l in open(C + '/list.txt', encoding='utf8'):
    n,u,a,b,m=l.rstrip('\n').split('\t'); f=u.replace('\\', '/').split(V.rsplit('/', 1)[1] + '/', 1)[1]
    tot[f]+=1; k=(f,m); meth[k][0]+=1
    if hit[int(n)]: ok[f]+=1; meth[k][1]+=1
    else: lines[f].add(int(a))
if len(sys.argv)>1:
    f=sys.argv[1]; src=open(V + '/' + f,encoding='utf8').read().split('\n')
    for a in sorted(lines[f]): print(a,src[a-1].strip()[:170])
else:
    for f in sorted(tot,key=lambda f:tot[f]-ok[f],reverse=True)[:60]: print(f'{f:45}{ok[f]:6}/{tot[f]:<6}{100*ok[f]//tot[f]}%')
    print(sum(ok.values()),sum(tot.values()),sum(ok.values())/sum(tot.values()))
