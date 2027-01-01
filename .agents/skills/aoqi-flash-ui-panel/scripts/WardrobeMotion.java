// Offline compiler for the supplied first-generation skinview clips. Run from project root.
// javac -cp "LocalAssets/tools/ffdec/lib/*" -d LocalAssets/work/wardrobe_motion .agents/skills/aoqi-flash-ui-panel/scripts/WardrobeMotion.java
// java -Xmx4g -cp "LocalAssets/tools/ffdec/lib/*;LocalAssets/work/wardrobe_motion" WardrobeMotion
import com.jpexs.decompiler.flash.SWF;
import com.jpexs.decompiler.flash.exporters.commonshape.Matrix;
import com.jpexs.decompiler.flash.tags.DefineSpriteTag;
import com.jpexs.decompiler.flash.timeline.*;
import com.jpexs.decompiler.flash.types.RECT;
import java.io.*;
import java.util.*;
import java.awt.image.BufferedImage;
import java.awt.Graphics2D;
import java.nio.file.*;
import java.util.concurrent.*;
import javax.imageio.ImageIO;

public class WardrobeMotion {
    // id, _B part index, exported sprite, independently timed frames.
    // A negative fourth field identifies a stopped parent sprite. Its last frame's
    // children keep playing. Pairs after it are inclusive end-depth and period.
    static final int[][] clips = {
        {724,1,83,80}, {755,1,50,79}, {737,1,101,-99,5,43,11,27,142,43},
        {783,1,60,-58,1,8,12,27}, {851,1,713,-711,21,40,385,100,468,12},
        {722,1,413,-411,325,1,456,37,473,30}, {734,1,280,-277,18,37,35,41,144,60,160,12},
        {30,0,6,6}, {317,0,8,20}, {317,1,16,20}, {322,0,9,-8,73,38,77,25},
        {408,0,8,6}, {480,1,32,60}, {490,1,10,35}, {491,1,18,20}, {548,2,36,20},
        {557,0,34,25}, {557,1,61,45}, {635,1,19,25}, {377,1,41,20},
        {378,1,38,9}, {379,1,45,30}, {573,0,26,593}, {585,1,20,25}
    };
    static final Path input = Paths.get("LocalAssets/raw/aoqi-flash/paperdoll_all_versions/skinviews");
    static final Path output = Paths.get("ExternalData/packs/base/paperdoll/skinmotion");
    static final int SIZE = 1536;
    final SWF swf;
    final int id, root;
    final String key;
    final RECT bounds;
    final List<String> tracks = new ArrayList<>();
    BufferedImage atlas;
    int page, x, y, row, right;
    DefineSpriteTag sprite(int n) { return (DefineSpriteTag)swf.getCharacter(n); }

    WardrobeMotion(int[] clip)throws Exception {
        id=clip[0]; root=clip[2];
        key=String.format("a%06d_%d",id,clip[1]);
        try(InputStream in=Files.newInputStream(input.resolve(String.format("skinview__a%06d.swf",id)))){
            swf=new SWF(in,false);
        }
        if (!sprite(root).getClassNames().contains(key.replace("_","")+"_B"))
            throw new IOException("Changed symbol for "+key);
        bounds=new RECT(sprite(root).getRect());
        // Preserve filters outside vector bounds; align local origin to a half Flash pixel.
        bounds.Xmin=Math.floorDiv(bounds.Xmin,10)*10-500;
        bounds.Ymin=Math.floorDiv(bounds.Ymin,10)*10-500;
        bounds.Xmax+=500; bounds.Ymax+=500;
        if (id==851) {
            // Nested _99958_18 freezes on frame 13.
            for(int i=0;i<99;i++)
                for(DepthState d:sprite(711).getTimeline().getFrame(i).layers.values())
                    if(d.characterId==219) d.time=Math.min(d.time,12);
        }
        // Separate full-size still for grid thumbnails and stable stage framing.
        int pose=id==724 || id==755 ? 42 : clip[3]<0 ? sprite(-clip[3]).getTimeline().getFrameCount()-1 : 0;
        String poster = "null";
        if (pose>0) {
            BufferedImage im=render(pose);
            int[] box=trim(im);
            ImageIO.write(im.getSubimage(box[0],box[1],box[2],box[3]),"png",output.resolve(key+"_pose.png").toFile());
            poster="["+(bounds.Xmin/10+box[0])+","+(bounds.Ymin/10+box[1])+","+box[2]+","+box[3]+"]";
        }
        int intro=0;
        if(clip[3]>0) track(0,clip[3],null);
        else {
            Timeline parent=sprite(-clip[3]).getTimeline();
            intro=parent.getFrameCount()-1;
            if(intro>0) track(0,intro,null);
            Frame end=parent.getFrame(intro);
            int low=0;
            for(int i=4;i<clip.length;i+=2){
                for(DepthState d:end.layers.values()) d.isVisible=d.depth>=low && d.depth<=clip[i];
                track(intro,clip[i+1],end);
                low=clip[i]+1;
            }
            if(end.layers.lastKey()>=low)throw new IOException("Unexpected depth "+key);
        }
        String json="{\"poster\":"+poster+",\"intro\":"+intro+",\"tracks\":["+String.join(",",tracks)+"]}";
        Files.write(output.resolve(key+".json"),json.getBytes("UTF-8"));
        System.out.println(key+" "+page+" pages");
    }

    BufferedImage render(int frame){
        // A one-frame export symbol can contain moving grandchildren. Advance its
        // local clock through the entire hierarchy, relative to each placement.
        return SWF.frameToImageGet(sprite(root).getTimeline(),0,frame,null,0,bounds,new Matrix(),null,null,2,true,2).getBufferedImage();
    }

    void track(int start,int count,Frame end)throws Exception{
        List<String> cells=new ArrayList<>();
        Map<String,String> seen=new HashMap<>();
        for(int i=0;i<count;i++){
            if(end!=null && i>0)for(DepthState d:end.layers.values()) d.time++;
            BufferedImage image=render(end==null?i:start);
            cells.add(pack(image,seen));
        }
        if(end!=null)for(DepthState d:end.layers.values()) d.time-=count-1;
        flush();
        tracks.add("{\"frames\":["+String.join(",",cells)+"]}");
    }

    int[] trim(BufferedImage im){
        int w=im.getWidth(),h=im.getHeight(),l=w,r=0,t=h,b=0;
        int[] pixels=((java.awt.image.DataBufferInt)im.getRaster().getDataBuffer()).getData();
        for(int j=0;j<h;j++)for(int i=0;i<w;i++)if((pixels[j*w+i]>>>24)>0){
            l=Math.min(l,i);r=Math.max(r,i+1);t=Math.min(t,j);b=Math.max(b,j+1);
        }
        return l>=r ? null : new int[]{l,t,r-l,b-t};
    }

    String pack(BufferedImage im,Map<String,String> seen)throws Exception{
        int[] box=trim(im);
        if(box==null)return "null";
        int l=box[0],t=box[1],w=box[2],h=box[3],r=l+w,b=t+h;
        int[] pixels=((java.awt.image.DataBufferInt)im.getRaster().getDataBuffer()).getData();
        String hash=w+"_"+h+"_"+Arrays.hashCode(pixels);
        String rect=seen.get(hash);
        if(rect==null){
            if(x+w+2>SIZE){ x=0;y+=row;row=0; }
            if(y+h+2>SIZE)flush();
            if(w+2>SIZE||h+2>SIZE)throw new IOException("Oversize "+key+" "+w+"x"+h);
            if(atlas==null)atlas=new BufferedImage(SIZE,SIZE,BufferedImage.TYPE_INT_ARGB);
            Graphics2D g=atlas.createGraphics();
            g.drawImage(im,x+1,y+1,x+w+1,y+h+1,l,t,r,b,null);
            g.dispose();
            rect=page+","+(x+1)+","+(y+1)+","+w+","+h;
            seen.put(hash,rect);
            x+=w+2;right=Math.max(right,x);row=Math.max(row,h+2);
        }
        return "["+rect+","+(bounds.Xmin/10+l)+","+(bounds.Ymin/10+t)+"]";
    }

    void flush()throws IOException{
        if(atlas==null)return;
        ImageIO.write(atlas.getSubimage(0,0,right,y+row),"png",output.resolve(key+"_"+page+".png").toFile());
        page++;atlas=null;x=y=row=right=0;
    }

    public static void main(String[] args)throws Exception{
        Files.createDirectories(output);
        ImageIO.setUseCache(false);
        ExecutorService pool=Executors.newFixedThreadPool(4);
        List<Future<?>> jobs=new ArrayList<>();
        for(int[] clip:clips)if(args.length==0||Arrays.asList(args).contains(""+clip[0]))
            jobs.add(pool.submit(()->new WardrobeMotion(clip)));
        pool.shutdown();
        for(Future<?> job:jobs)job.get();
    }
}
