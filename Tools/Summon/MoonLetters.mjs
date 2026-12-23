// 从用户提供的简中录屏分离固定美术字。只导出文字的透明图层，不保留人物或星云。
import {createReadStream} from 'node:fs';
import {createHash} from 'node:crypto';
import {execFileSync} from 'node:child_process';

const movie=process.argv[2];
const hash=createHash('sha256');
for await(const chunk of createReadStream(movie)) hash.update(chunk);
const fingerprint=hash.digest('hex');
if(fingerprint!=='9abb843f3bbaab81a545c913713f09b752adcc72850dd054ae62fbcc13c923d6') throw new Error('Wrong moonlight source recording');
const opts={timeout:30000,windowsHide:true,maxBuffer:32*1024*1024};
const frames=execFileSync('ffmpeg',['-v','error','-ss','217.04','-t','3.1','-i',movie,'-an',
    '-vf','fps=6,crop=1000:370:1044:430','-f','rawvideo','-pix_fmt','rgb24','pipe:1'],opts);
const stride=1000*370*3;
if(frames.length!==19*stride) throw new Error('Expected 19 moonlight samples');

// 将颜色或覆盖率限制在有效范围。参数 value（number）为原始比例，返回 number，范围 0 到 1。
function unit(value) { return Math.min(1,Math.max(0,value)); }

// 按原图分区测量静止字形。参数 name（string）为字图标识，x0、y0、width、height（number）为采样区域的像素坐标和宽高。
// 返回 string，即带透明通道的 PNG 字节经 Base64 编码的结果。
function letters(name,x0,y0,width,height) {
    const gold=name==='LunarTitle';
    const output=Buffer.alloc(width*height*4);
    const coverage=new Float32Array(width*height);
    const sample=new Uint8Array(19);
    for(let y=0;y<height;y++) for(let x=0;x<width;x++) {
        const row=y+y0, col=x+x0;
        const blue=row<278;
        if(gold ? (row<22||row>194||col<162||col>842) :
            (blue ? (row<230||row>271||col<243||col>759) : (row<288||row>339||col<26||col>966||(row>333&&(col<335||col>380))))) continue;
        const pixel=y*width+x;
        for(let n=0,i=(row*1000+col)*3;n<19;n++,i+=stride) {
            const r=frames[i],g=frames[i+1],b=frames[i+2];
            sample[n]=gold ? Math.max(0,r-b) : Math.round(.299*r+.587*g+.114*b);
        }
        sample.sort();
        const low=sample[2], median=sample[9], high=sample[16];
        const stable=unit(1-Math.max(0,high-low-12)/72);
        const alpha=gold ? unit((low+median-28)/124) : unit((low*.75+median*.25-(blue?65:88))/(blue?95:126));
        coverage[pixel]=alpha*stable;
        for(let c=0;c<3;c++){
            for(let n=0,i=(row*1000+col)*3+c;n<19;n++,i+=stride) sample[n]=frames[i];
            output[pixel*4+c]=sample.sort()[9];
        }
    }
    // 利用笔画外缘的透明度产生同一字图的阴影。金字的硬投影向右下偏移，说明文字使用较宽的暗边。
    // 分两次按行、列累计，避免对每个像素遍历二维窗口。
    let blur=coverage;
    let fine;
    for(const radius of (gold?[1,4,7,12]:[1,4,6,12])) {
        for(const step of [1,width]) {
            const next=new Float32Array(blur.length);
            for(let line=0;line<(step===1?height:width);line++){
                const start=step===1?line*width:line;
                const end=step===1?width:height;
                let sum=0;
                for(let i=-radius;i<end;i++){
                    if(i+radius<end) sum+=blur[start+(i+radius)*step];
                    if(i-radius-1>=0) sum-=blur[start+(i-radius-1)*step];
                    if(i>=0) next[start+i*step]=sum/(2*radius+1);
                }
            }
            blur=next;
        }
        if(radius===1) fine=blur;
    }
    for(let i=0;i<coverage.length;i++){
        // 合成前平滑字形覆盖率，保留细横线。小字在浅色衣袖上也需要自身的暗边。
        const ink=unit(coverage[i]*(gold ? .52:.92)+fine[i]*(gold ? .48:.48));
        const offset=gold ? (fine[i-width*5-3]||0) : 0;
        const edge=unit(blur[i]*(gold?2.1:5.9));
        const shadow=Math.max((gold ? .79:.94)*edge,offset*.98, gold?0:unit(fine[i]*3.6));
        const total=ink+(1-ink)*shadow;
        const outline=offset>.5?[44,59,127]:[17,12,49];
        for(let c=0;c<3;c++) {
            const value=output[i*4+c]*(gold?1:1.055);
            output[i*4+c]=total>.005?Math.min(255,Math.round((ink*value+(1-ink)*shadow*outline[c])/total)):0;
        }
        output[i*4+3]=Math.round(unit(total)*255);
    }
    // 在预乘颜色下做一次亚像素平滑，避免字边出现锯齿或透明像素的底色。
    for(const step of [1,width]) {
        const pixels=Buffer.from(output);
        const side=gold ? .26 : .18;
        for(let i=step*4;i<pixels.length-step*4;i+=4) {
            const left=i-step*4, right=i+step*4;
            const a=pixels[left+3]*side, b=pixels[i+3]*(1-2*side), c=pixels[right+3]*side;
            const alpha=a+b+c;
            if(!alpha) continue;
            for(let n=0;n<3;n++)
                output[i+n]=Math.round((a*pixels[left+n]+b*pixels[i+n]+c*pixels[right+n])/alpha);
            output[i+3]=Math.round(alpha);
        }
    }
    return execFileSync('ffmpeg',['-v','error','-f','rawvideo','-pix_fmt','rgba','-s',width+'x'+height,
        '-i','pipe:0','-frames:v','1','-compression_level','9','-f','image2pipe','-vcodec','png','pipe:1'],
        {...opts,input:output}).toString('base64');
}

process.stdout.write(JSON.stringify({fingerprint,LunarTitle:letters('LunarTitle',138,0,724,220),
    LunarInfo:letters('LunarInfo',0,210,1000,160)}));
