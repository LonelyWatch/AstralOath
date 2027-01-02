"""Read the node trees and authored line ends from the twelve Cocos Studio CSBs."""
import math
import re
import struct

SIGNS={"aries":"ram","taurus":"bull","gemini":"twins","cancer":"crab","leo":"lion","virgo":"maiden",
       "libra":"scales","scorpio":"scorpion","sagittarius":"archer","capricorn":"goat","aquarius":"waterbearer","pisces":"fish"}

def chart(sign,data):
    def unpack(fmt,offset):
        return struct.unpack_from("<"+fmt,data,offset)
    def target(at):
        return at+unpack("I",at)[0]
    def fields(at):
        start=at-unpack("i",at)[0]
        size=unpack("H",start)[0]
        return [at+n if n else 0 for n in unpack("H"*((size-4)//2),start+4)]
    def string(at):
        p=target(at)
        return data[p+4:p+4+unpack("I",p)[0]].decode()
    nodes=[]; lines=[]
    def visit(at):
        node=fields(at);kind=string(node[0])
        options=fields(target(fields(target(node[2]))[0]))
        widget=options if kind=="Node" else fields(target(options[0]))
        name=string(widget[0]); x,y=unpack("ff",widget[7])
        if kind=="SingleNode" and re.fullmatch(r"\d+_?",name):
            nodes.append((int(name.rstrip("_")),name.endswith("_"),x,y))
        if kind=="Sprite" and re.fullmatch(r"l_\d+(?:_\d+)?",name):
            rotation=math.radians(unpack("ff",widget[2])[0])
            length=unpack("ff",widget[11])[1]*unpack("ff",widget[8])[1]
            dx,dy=math.sin(rotation)*length,math.cos(rotation)*length
            # Unity 连线以底边中心为轴。按原图锚点平移起点，保留贴图朝向和线段长度。
            anchor_x,anchor_y=unpack("ff",widget[9])
            if anchor_x!=.5:
                raise ValueError(f"{sign}/{name}: unsupported horizontal pivot {anchor_x}")
            lines.append({"x":round(x-anchor_y*dx,3),"y":round(y-anchor_y*dy,3),"dx":round(dx,3),
                          "dy":round(dy,3),"width":round(abs(unpack("ff",widget[11])[0]*unpack("ff",widget[8])[0]),3)})
        if node[1]:
            p=target(node[1])
            for index in range(unpack("I",p)[0]):visit(target(p+4+4*index))
    visit(target(fields(target(0))[3]))
    nodes.sort()
    assert sum(n[1] for n in nodes)==6,(sign,nodes)
    assert nodes and lines
    return {"sign":sign,"points":[{"x":round(x,3),"y":round(y,3),"major":big} for _,big,x,y in nodes],"edges":lines}
