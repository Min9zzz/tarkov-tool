import subprocess, pathlib
root=pathlib.Path(__file__).resolve().parent
node=r'C:\Users\Administrator\.dsh\dsh-runtimes\dsh-next-primary-runtime\dependencies\node\bin\node.exe'
r=subprocess.run([node,'--check',str(root/'app'/'app.js')],capture_output=True,text=True,encoding='utf-8',errors='replace',timeout=60)
out='exit='+str(r.returncode)+'\nOUT:\n'+(r.stdout or '')+'\nERR:\n'+(r.stderr or '')
(root/'node_check_app.txt').write_text(out,encoding='utf-8')
print(out)
