# User-facing text must use translation keys only, including English. Edit language resources first.
"""Writes the guides of languages.txt as readable files, so that the program and the files always say the same."""
import re,sys
from pathlib import Path
root=Path(__file__).resolve().parent.parent;rows={}
for line in (root/"languages.txt").read_text(encoding="utf-8-sig").splitlines():
    part=line.split("|")
    if len(part)==3 and part[0].startswith("guide."):rows[part[0]]=part[1:]
topics=sorted({m[1] for k in rows if (m:=re.fullmatch(r"guide\.([a-z_]+)\.title",k))})
for place,code in enumerate(("en","ru")):
    folder=root/"docs"/"guides"/code;folder.mkdir(parents=True,exist_ok=True);say=lambda key:rows[key][place].replace("\\n","\n")
    for topic in topics:
        text="# "+say(f"guide.{topic}.title")+"\n";n=1
        while f"guide.{topic}.h{n}" in rows:text+=f"\n## {say(f'guide.{topic}.h{n}')}\n\n"+say(f"guide.{topic}.t{n}").replace("\n","\n\n")+"\n";n+=1
        (folder/(topic+".md")).write_text(text,encoding="utf-8",newline="\n")
    (folder/"README.md").write_text("# "+say("guide.all")+"\n\n"+"".join(f"- [{say(f'guide.{t}.title')}]({t}.md)\n" for t in topics),encoding="utf-8",newline="\n")
print(len(topics))
