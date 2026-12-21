package br.local.midiaviewer

import androidx.compose.foundation.gestures.*
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.input.pointer.*
import androidx.compose.ui.unit.dp
import kotlin.math.*

class Display {
    var scale by mutableFloatStateOf(1f)
    var pan by mutableStateOf(Offset.Zero)
    var rotation by mutableFloatStateOf(0f)
    var flipX by mutableStateOf(false)
    var flipY by mutableStateOf(false)
    var aspect by mutableIntStateOf(0)
    var controls by mutableStateOf(true)
    var locked by mutableStateOf(false)
    var feedback by mutableStateOf("")
    var touch by mutableIntStateOf(0)
    var seeking by mutableStateOf<Double?>(null)
    var dragging by mutableStateOf(false)
    var boosted by mutableStateOf(false)
    fun notify(text:String) {feedback=text;touch++}
    fun reset() {scale=1f;pan=Offset.Zero;rotation=0f;flipX=false;flipY=false;aspect=0}
    fun transform(factor:Float,center:Offset,delta:Offset,width:Int,height:Int) {
        val newScale=(scale*factor).coerceIn(1f,8f)
        val anchor=center-Offset(width/2f,height/2f)
        val move=anchor+(pan-anchor)*(newScale/scale)+delta
        val bound=Offset(width*(newScale-1)/2,height*(newScale-1)/2)
        pan=Offset(move.x.coerceIn(-bound.x,bound.x),move.y.coerceIn(-bound.y,bound.y))
        scale=newScale
    }
}

fun Modifier.playerGestures(s:Session,d:Display,video:Video?,context:android.content.Context):Modifier {
    if (d.locked) return this
    return pointerInput(d) {
        detectTapGestures(
            onTap={d.controls=!d.controls;d.touch++},
            onDoubleTap={point->
                d.touch++
                when {
                    video==null -> d.transform(if(d.scale>1)1/d.scale else 2f,point,Offset.Zero,size.width,size.height)
                    point.x<size.width/3f -> {video.seek(video.pos-10);d.notify("−10 s")}
                    point.x>size.width*2/3f -> {video.seek(video.pos+10);d.notify("+10 s")}
                    else -> {s.paused=!s.paused;d.notify(if(s.paused)context.getString(R.string.paused) else context.getString(R.string.play))}
                }
            },
            onPress={
                try {tryAwaitRelease()} finally {
                    if(d.boosted){d.boosted=false;video?.speed(s.speed);d.feedback=""}
                }
            },
            onLongPress={point->
                if(video!=null && point.x in size.width/3f..size.width*2/3f && !s.paused && s.speed<2){
                    d.boosted=true;video.speed(2.0);d.notify("2×")
                }
            }
        )
    }.pointerInput(d) {
        val threshold=48.dp.toPx()
        try {
            awaitEachGesture {
                val start=awaitFirstDown(requireUnconsumed=false).position
                val zone=(start.x*3/size.width).toInt().coerceIn(0,2)
                val initial=video?.pos ?: 0.0
                val volume=s.volume
                val light=if(s.brightness<0) .55f else s.brightness
                var axis=""
                var delta=Offset.Zero
                var cancelled=false
                while(true){
                    val event=awaitPointerEvent()
                    val changes=event.changes
                    if(changes.none {it.pressed})break
                    if(changes.any { it.isConsumed } || d.boosted){cancelled=true;break}
                    delta=changes.first().position-start
                    if(changes.size>1) axis=if(video==null)"zoom" else "cancel"
                    if(axis=="" && delta.getDistance()>viewConfiguration.touchSlop) {
                        axis=when{
                            d.scale>1 -> "zoom"
                            abs(delta.x)>abs(delta.y) -> "horizontal"
                            else -> "vertical"
                        }
                    }
                    if(axis=="") continue
                    d.dragging=true
                    when(axis) {
                        "zoom" -> {
                            val center=event.calculateCentroid()
                            if(center!=Offset.Unspecified) d.transform(event.calculateZoom(),center,event.calculatePan(),size.width,size.height)
                        }
                        "horizontal" -> if(video!=null){
                            val target=(initial+delta.x/size.width*min(120.0,video.duration)).coerceIn(0.0,video.duration)
                            d.seeking=target
                            d.feedback=clock(target)+"   "+(if(target>=initial)"+" else "−")+clock(abs(target-initial))
                        }
                        "vertical" -> if(video!=null && zone!=1){
                            val amount=-delta.y/size.height
                            if(zone==0){
                                s.brightness=(light+amount).coerceIn(.02f,1f)
                                d.feedback=context.getString(R.string.brightness)+"  "+(s.brightness*100).roundToInt()+"%"
                            }else{
                                s.volume=(volume+amount).coerceIn(0f,1f)
                                video.volume(s.volume)
                                d.feedback=context.getString(R.string.volume)+"  "+(s.volume*100).roundToInt()+"%"
                            }
                        }
                    }
                    changes.forEach {it.consume()}
                }
                if(!cancelled) when {
                    axis=="horizontal" && video!=null -> d.seeking?.let{video.seek(it)}
                    axis=="horizontal" && abs(delta.x)>threshold -> s.move(if(delta.x<0)1 else -1)
                    axis=="vertical" && zone==1 && abs(delta.y)>threshold -> s.move(if(delta.y<0)1 else -1)
                }
                d.dragging=false;d.seeking=null;d.touch++
            }
        } finally {
            d.dragging=false;d.seeking=null
            if(d.boosted){d.boosted=false;video?.speed(s.speed)}
        }
    }
}
