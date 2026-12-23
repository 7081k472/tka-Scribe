namespace TkaScribe;
// Device frame counters and QPC can be unreliable after Bluetooth profile changes.
// Never allow a bad counter to rewind recorded audio or reset recognition per packet.
internal sealed class PacketClock(int rate)
{
    internal record Stamp(long StartNs,long MissingFrames,bool Reset);
    bool initialized,positionReliable=true,armed=true;long expected,lastPosition,lastQpc,endNs,healthyFrames;int leading;
    public Stamp Observe(long position,int frames,long qpc100ns,bool timestampError,bool discontinuity,long arrivalNs){
        long duration=(long)(frames*1e9/rate);
        long anchor=!timestampError&&qpc100ns>0&&qpc100ns<=arrivalNs/100+1_000_000?qpc100ns*100:arrivalNs-duration;
        if(!initialized){initialized=true;expected=position+frames;lastPosition=position;lastQpc=qpc100ns;endNs=anchor+duration;return new(anchor,0,false);}
        bool badPosition=timestampError||position<0||position<expected;
        if(!timestampError&&qpc100ns>lastQpc&&lastQpc>0&&position>expected&&Math.Abs((qpc100ns-lastQpc)*100-(position-lastPosition)*1e9/rate)>2_000_000)badPosition=true;
        if(badPosition)positionReliable=false;
        long missing=positionReliable?Math.Max(0,position-expected):0;
        // A driver flag alone is not proof of a broken timeline. Pad small, measured
        // gaps; reset only for >1s device loss or a flagged >100ms QPC jump when
        // the position counter is already unreliable. Arrival jitter is ignored.
        bool reset=missing>rate||(discontinuity&&armed&&!positionReliable&&!timestampError&&qpc100ns>0&&anchor-endNs>100_000_000);
        // 0.15.2.1 (session log 2026-12-23: computer audio 55 s too early for ten minutes after the PC was unlocked): the device time jumped, but the
        // driver neither set the flag nor moved the position. When the device time and the arrival both stay more than a second ahead of the
        // timeline for three packets, the timeline moves. A late delivery (only the arrival is ahead) or a single wrong time stamp does not count.
        long due=endNs+(long)(missing*1e9/rate);bool ahead=!timestampError&&qpc100ns>0&&qpc100ns<=arrivalNs/100+1_000_000&&anchor-due>1_000_000_000&&arrivalNs-duration-due>1_000_000_000;
        leading=ahead?leading+1:0;if(leading>=3)reset=true;if(reset)leading=0;
        if(discontinuity){healthyFrames=0;if(reset)armed=false;}
        else if((healthyFrames+=frames)>=rate/2)armed=true;
        long start=reset?Math.Max(endNs,anchor):endNs+(long)(missing*1e9/rate);
        if(reset)missing=0;
        expected=position+frames;lastPosition=position;lastQpc=timestampError?0:qpc100ns;endNs=start+duration;
        return new(start,missing,reset);
    }
}
