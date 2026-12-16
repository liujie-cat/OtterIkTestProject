"""Compare Unity forepaw captures in the same chest frame (Blender 5.2).
blender -b --factory-startup -P Tools/Blender/forearm_review.py -- CoveArms SatinFinal
Pass the new and old OtterSkinReview capture prefixes, respectively.
"""
import sys,runpy
from pathlib import Path
import numpy as np
args=sys.argv[sys.argv.index('--')+1:]
sys.argv+=['--studio','--water','--satin']
lib=runpy.run_path(str(Path(__file__).with_name('shore_review.py')))
scene=lib['scene']
out=lib['src']/'forearms'
out.mkdir(exist_ok=True)
shoot=lib['shoot']
shoot.__globals__['out']=out
lib['floor'].hide_render=True
lib['sky'].inputs[0].default_value=(.47,.75,.87,1.)
lib['sky'].inputs[1].default_value=.74
lib['key'].location=(.18,-.52,-.56)
lib['fill'].location=(-.58,.1,-.22)
lib['rim'].location=(.28,.32,.68)
for light in ['key','fill','rim']:
    ob=lib[light]
    lib['point_to'](ob,ob.location,(0,-.075,.13))
lib['key'].data.energy=9.4
lib['fill'].data.energy=4.5
lib['rim'].data.energy=11
otter=lib['Otter']('Luma',False)
S=np.array([[-1,0,0,0],[0,0,1,0],[0,-1,0,0],[0,0,0,1.]])
def place(run,index):
    lib['args'][0]=run
    path=next((lib['root']/'Library/OtterSkinReview'/(run+'ForeRest')).glob(f'{index:04d}-*.txt'))
    data=next(l for l in path.read_text().splitlines() if l.startswith('spine_03.x '))
    mat=np.linalg.inv(S.T@np.array(data.split()[1:],float).reshape(4,4).T@S)
    otter.place(otter.pose(('ForeRest',index))@mat[:3,:3].T+mat[:3,3])
baseline=args[1] if len(args)>1 and not args[1].startswith('--') else 'SatinFinal'
for run,tag,index in [(baseline,'Before',220),(args[0],'Cruise',220),(args[0],'Sprint',315)]:
    place(run,index)
    shoot(tag+'_side',(0,-.017,.138),(1,-.48,-.106),.685,1280,768)
    shoot(tag+'_paws',(0,-.126,.095),(.12,-.56,-1),.342,1280,960)

lib['boards'](custom=(2172,1470,[('','Comparison',[
    ('Before_side',-546,411,1080,648),('Cruise_side',546,411,1080,648),
    ('Before_paws',-546,-330,1080,810),('Cruise_paws',546,-330,1080,810)])]))
