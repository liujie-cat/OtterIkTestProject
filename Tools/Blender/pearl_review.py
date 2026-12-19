"""Same-pose closeups of the previous and current Luma. Use --draft for the working model."""
import sys,runpy
from pathlib import Path
args=sys.argv[sys.argv.index('--')+1:]
sys.argv+=['--studio','--water','--pearl']
source=Path(__file__).with_name('shore_review.py')
env=runpy.run_path(str(source))
scene=env['scene']
src=env['src']
out=env['out']
V=env['V']
shoot=env['shoot']
Otter=env['Otter']
floor=env['floor']
sky=env['sky']
floor.hide_render=True
water=env['water_sheet']()
water.location.z=.163
sky.inputs[0].default_value=(.48,.77,1.,1.)
sky.inputs[1].default_value=.71
env['fill'].data.energy=6.
env['fill'].data.color=(.76,.94,1.)
env['key'].data.energy=14
env['rim'].data.energy=14
env['rim'].data.color=(.64,.89,1.)
def load(prior):
    path=src/'before_pearl/sea_otter.blend' if prior else out/'Luma.blend' if '--draft' in args else src/'sea_otter.blend'
    return Otter('Luma',False,path=path)
for prior in (True,False):
    if prior and '--solo' in args:continue
    label='Shoal' if prior else 'Pearl'
    pet=load(prior)
    xyz=pet.pose(('Idle',100))
    pet.place(xyz)
    # Same lens, fill and framing for both sculpts.
    focus=V((.018,-.142,.211))
    shoot(label+'_float',focus+V((-.014,-.014,.038)),(.94,.88,.62),.242,1080,928)
    if '--portrait' not in args and not prior:
        shoot(label+'_front',focus+V((-.01,-.012,.03)),(.216,.785,.581),.243,1080,928)
        shoot(label+'_angle',focus+V((-.01,.008,.029)),(1,.23,.24),.264,1080,928)
        shoot(label+'_raft',(0,.047,.207),(.94,.88,.62),.650,1440,960)
        pet.place(pet.pose(('SurfaceStroke',410)))
        water.hide_render=True
        floor.hide_render=False
        shoot(label+'_swim',(0,.013,.146),(1,-.70,.10),.694,1440,960)
        water.hide_render=False
        floor.hide_render=True
    pet.obj.hide_render=True
if '--portrait' not in args:
    floor.hide_render=False
    water.hide_render=True
    land=Otter('Luma',True)
    land.place(land.pose())
    shoot('Pearl_land',(0,-.027,.141),(1,-.34,.156),.70,1590,886)
    land.obj.hide_render=True
    if '--solo' not in args:env['boards'](portraits=True)

