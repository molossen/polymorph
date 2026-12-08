import sys,json
en=open('en_lines.txt',encoding='utf-8').read().split('\n')
# printed index -> key (lines 720 and 732 are continuations of 719 / 731)
keys={}
for i,l in enumerate(en):
    if i in (720,732): continue
    keys[i]=l
keys[719]=en[719]+'\n'+en[720]; keys[731]=en[731]+'\n'+en[732]
def build(code):
    d={}
    for line in open(code+'.txt',encoding='utf-8').read().split('\n'):
        if '|' not in line: continue
        i,t=line.split('|',1); i=int(i)
        if i not in keys: print('bad idx',code,i); continue
        t=t.replace('\\n','\n')
        if t and t!=keys[i]: d[keys[i]]=t
    missing=[i for i in keys if keys[i] not in d]
    json.dump(d,open(code+'.json','w',encoding='utf-8'),ensure_ascii=False,indent=0,sort_keys=True)
    print(code,len(d),'translated, same/missing',len(missing))
for c in sys.argv[1:]: build(c)
