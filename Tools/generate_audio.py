"""Make Byte Pop's music and sound effects.

Every sound is synthesized here with Python's standard library: no samples, no downloads.
Running it rewrites the 19 WAV files in Assets/BytePop/Audio (2 music tracks, 17 sound effects)
byte for byte, because the random seed is fixed.

    python Tools/generate_audio.py [output folder]
"""
import sys
import math, wave, random, array, pathlib
from math import sin, exp, pi
root=pathlib.Path(sys.argv[1] if len(sys.argv)>1 else 'Assets/BytePop/Audio')
rate=24000
rng=random.Random(513)
def start(seconds):
 global samples
 samples=[0.0]*round(rate*seconds)
def tone(at,f,d,v=1,kind='bell',bend=0):
 for i in range(round(d*rate)):
  t=i/rate
  x=2*pi*(f*t+bend*t*t/2)
  env=min(1,t*260)*exp(-4*t/d)*min(1,(d-t)*80)
  if kind=='shake': val=rng.uniform(-1,1)*sin(2*pi*23*t)
  elif kind=='bass': val=sin(x)+.17*sin(2*x)
  elif kind=='pluck': val=sin(x)+.27*sin(2*x)*exp(-12*t)+.12*sin(3*x)
  else: val=sin(x)+.18*sin(2.01*x)*exp(-8*t)+.08*sin(4.1*x)
  samples[(round(at*rate)+i)%len(samples)]+=v*env*val
def save(name):
 p=root/(name+'.wav');p.parent.mkdir(exist_ok=True,parents=True)
 scale=24500/max(map(abs,samples))
 with wave.open(str(p),'wb') as out:
  out.setparams((1,2,rate,0,'NONE','NONE'))
  out.writeframes(array.array('h',(round(x*scale) for x in samples)).tobytes())
def note(n): return 440*2**((n-69)/12)
for name,f,d,b in [('Click',690,.08,-3050),('Tab',510,.12,1200),('Open',390,.16,2850),('Close',660,.15,-3100),('Pop',355,.16,5600),('Invalid',230,.12,-780),('Select',950,.12,1000),('Hammer',185,.23,-430),('Error',350,.24,-850)]:
 start(d+.02);tone(0,f,d,1,'pluck',b)
 if name=='Hammer':tone(.003,110,.08,.6,'shake')
 save('SFX/'+name)
for name,notes,gap in [('Cascade',[64,67,72,76],.047),('Shuffle',[74,67,76,69,79,72],.046),('Goal',[76,83],.095),('Win',[67,72,76,79,84],.135),('Lose',[69,65,62],.18),('Coins',[88,93],.065),('Purchase',[78,81,90],.09),('Claim',[72,79,84,88,91],.105)]:
 start(len(notes)*gap+.65)
 for j,n in enumerate(notes):tone(j*gap,note(n),.62 if j==len(notes)-1 else .24,1,'bell',1400 if name=='Cascade' else 0)
 if name=='Shuffle':tone(0,0,.32,.17,'shake')
 save('SFX/'+name)
for playing in (False,True):
 beat=60/(112 if playing else 92)
 start(64*beat)
 chords=[[48,55,64,67],[45,52,60,67],[41,48,57,64],[43,50,59,62],[40,47,55,62],[45,52,60,64],[41,48,57,60],[43,50,59,65]]
 melody=[[76,79,81,79,74],[72,76,79,76,72],[69,72,76,74,72],[71,74,79,76,74],[67,71,74,79,76],[72,76,81,83,79],[81,79,76,72,69],[74,71,67,69,71]]
 for bar in range(16):
  chord=chords[bar%8];base=bar*4*beat
  for k in [0,2]:
   tone(base+k*beat,note(chord[0]+(7 if k else 0)),beat*1.6,.46,'bass')
  for k in ([.5,1.5,2.5,3.5] if playing else [.75,2.5]):
   for j,n in enumerate(chord[1:]):tone(base+k*beat+j*.013,note(n),beat*.87,.15,'pluck')
  for j,k in enumerate([0,.5,1.5,2,3.25] if playing else [0,.75,1,2.5,3]):
   if (bar+j)%6==0:continue
   n=melody[bar%8][j]
   if bar>=8 and j%2:n=chord[2]+12
   tone(base+k*beat,note(n),beat*1.22,.38,'bell')
   tone(base+(k+.35)*beat,note(n),beat,.045,'bell')
  for k in range(8):
   tone(base+k*.5*beat,0,.065,.043 if playing else .018,'shake')
  for k in [1,3]:tone(base+k*beat,330,.082,.13,'pluck',-1600)
 save('Music/'+('Puzzle' if playing else 'BytePop'))
