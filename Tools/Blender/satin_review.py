"""Same-pose coat comparison of the previous and current Luma. Use --draft for the working model."""
import sys,runpy
from pathlib import Path
args=sys.argv[sys.argv.index('--')+1:]
sys.argv+=['--studio','--water','--satin']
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

for prior in (True,False):
    if prior and '--solo' in args:continue
    label='Pearl' if prior else 'Satin'
    path=src/'before_satin/sea_otter.blend' if prior else out/'Luma.blend' if '--draft' in args else src/'sea_otter.blend'
    pet=Otter('Luma',False,path=path)
    water.hide_render=False
    floor.hide_render=True
    pet.place(pet.pose(('Idle',100)))
    shoot(label+'_raft',(0,.047,.207),(.94,.88,.62),.650,1440,960)
    water.hide_render=True
    floor.hide_render=False
    if not prior:
        pet.place(pet.pose(('SurfaceStroke',410)))
        shoot(label+'_swim',(0,.013,.146),(1,-.70,.10),.694,1440,960)
    pet.obj.hide_render=True
    land=Otter('Luma',True,folder=src/'pearl' if prior else out)
    land.place(land.pose())
    shoot(label+'_land',(0,-.027,.138),(1,-.34,.156),.70,1440,960)
    land.obj.hide_render=True
if '--solo' not in args:env['boards']()
