package br.local.midiaviewer

import android.graphics.ImageDecoder
import android.graphics.drawable.Animatable
import android.graphics.drawable.Drawable
import android.widget.ImageView
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.*
import androidx.compose.material.icons.rounded.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.*
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.ui.graphics.*
import androidx.compose.ui.layout.layout
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.*
import androidx.compose.ui.viewinterop.AndroidView
import androidx.lifecycle.compose.LifecycleResumeEffect
import kotlinx.coroutines.*

@Composable
fun Viewer(s:Session,m:Media,activity:ComponentActivity){
    val d=remember{Display()}
    val v=remember{if(m.video) Video(activity,s,m) else null}
    var image by remember { mutableStateOf<Drawable?>(null) }
    var failed by remember {mutableStateOf(false)}
    var foreground by remember {mutableStateOf(false)}
    val ready=v?.loaded ?: (image!=null)
    val window=activity.window
    val screen=window.decorView
    DisposableEffect(Unit){
        screen.keepScreenOn=true
        onDispose {
            v?.release()
            (image as? Animatable)?.stop()
            screen.keepScreenOn=false
            window.attributes=window.attributes.apply {screenBrightness=-1f}
        }
    }
    LifecycleResumeEffect(Unit) {
        foreground=true
        onPauseOrDispose {foreground=false;v?.pause(true)}
    }
    BackHandler(s.panel=="" && (d.locked || d.scale>1f)) {
        if(d.locked)d.locked=false else {d.scale=1f;d.pan=androidx.compose.ui.geometry.Offset.Zero}
    }
    LaunchedEffect(s.brightness) {if(v!=null)window.attributes=window.attributes.apply{screenBrightness=s.brightness}}
    LaunchedEffect(v,foreground,ready,s.panel,s.paused) {
        v?.pause(!foreground || s.panel!="" || s.paused)
        (image as? Animatable)?.let {if(foreground && s.panel=="") it.start() else it.stop()}
    }
    LaunchedEffect(Unit) {
        if(v==null){
            try { image=Stream.image(s.url(m)) }
            catch(e:CancellationException){throw e}
            catch(e:ImageDecoder.DecodeException){s.incompatible(m)}
            catch(_:Exception){failed=true}
        }else while(isActive){delay(200);if(foreground)v.tick()}
    }
    LaunchedEffect(v,ready,d.aspect){if(ready)v?.aspect(d.aspect)}
    LaunchedEffect(v,ready,d.controls,d.locked) { if(ready) v?.subtitlesAboveControls(d.controls && !d.locked) }
    LaunchedEffect(d.touch,d.dragging,d.controls,s.paused,d.boosted,ready,s.panel){
        if(!d.dragging && !d.boosted){
            delay(850);d.feedback=""
            if(ready && !s.paused && s.panel=="") {delay(2400);d.controls=false}
        }
    }
    LaunchedEffect(ready,s.auto,s.interval,s.panel,d.scale,d.dragging,foreground,d.touch){
        if(ready && foreground && v==null && s.auto && s.panel=="" && !d.dragging && d.scale==1f){
            delay((s.interval*1000).toLong());s.move(1)
        }
    }
    Box(Modifier.fillMaxSize().background(Color.Black).clipToBounds()){
        if(v!=null) AndroidView(factory={v.view(it)},modifier=Modifier.fillMaxSize())
        if(image!=null) AndroidView(factory={ ImageView(it).apply{ setImageDrawable(image) } },
            modifier=Modifier.fillMaxSize().layout { measurable, constraints ->
                // Fit in the rotated viewport before applying user zoom and pan.
                val w=constraints.maxWidth
                val h=constraints.maxHeight
                val rotated=d.rotation%180f!=0f
                val child=measurable.measure(if(rotated) Constraints.fixed(h,w) else constraints)
                layout(w,h) { child.place((w-child.width)/2,(h-child.height)/2) }
            }.graphicsLayer {
                translationX=d.pan.x;translationY=d.pan.y;rotationZ=d.rotation
                scaleX=d.scale*(if(d.flipX)-1 else 1);scaleY=d.scale*(if(d.flipY)-1 else 1)
            },update={
                it.scaleType=listOf(ImageView.ScaleType.FIT_CENTER,ImageView.ScaleType.CENTER_CROP,
                    ImageView.ScaleType.FIT_XY,ImageView.ScaleType.CENTER)[d.aspect]
            })
        Box(Modifier.fillMaxSize().playerGestures(s,d,v,activity))
        if(d.controls && !d.locked) {
            Row(Modifier.fillMaxWidth().background(Brush.verticalGradient(listOf(Color.Black.copy(.87f),Color.Transparent)))
                .safeDrawingPadding().padding(bottom=24.dp),verticalAlignment=Alignment.CenterVertically) {
                Action(stringResource(R.string.gallery),Icons.AutoMirrored.Rounded.ArrowBack){s.open(null)}
                Column(Modifier.weight(1f)){
                    Text(m.name,maxLines=1,overflow=TextOverflow.Ellipsis,fontSize=15.sp)
                    Text("${s.cycle.pos+1} / ${s.queue.size}   ·   ${m.width} × ${m.height}",fontSize=12.sp,color=Dim)
                }
                Action(stringResource(R.string.playlist),Icons.AutoMirrored.Rounded.QueueMusic){s.panel="queue"}
                Action(stringResource(R.string.filters),Icons.Rounded.Tune,s.filter!=Filter()){s.panel="filter"}
                Action(stringResource(R.string.options),Icons.Rounded.MoreVert){s.panel="options"}
            }
            Column(Modifier.align(Alignment.BottomCenter).fillMaxWidth().background(
                Brush.verticalGradient(listOf(Color.Transparent,Color.Black.copy(.91f)))).navigationBarsPadding()
                .displayCutoutPadding().padding(horizontal=12.dp,vertical=6.dp),
                horizontalAlignment=Alignment.CenterHorizontally){
                if(v!=null) Row(verticalAlignment=Alignment.CenterVertically) {
                    Text(clock(d.seeking ?: v.pos),fontSize=12.sp)
                    Slider((d.seeking ?: v.pos).toFloat().coerceIn(0f,v.duration.toFloat().coerceAtLeast(1f)),
                        {d.seeking=it.toDouble();d.touch++},modifier=Modifier.weight(1f).padding(horizontal=8.dp),
                        valueRange=0f..v.duration.toFloat().coerceAtLeast(1f),
                        onValueChangeFinished={d.seeking?.let(v::seek);d.seeking=null})
                    Text(clock(v.duration),fontSize=12.sp)
                }
                Row(Modifier.horizontalScroll(rememberScrollState()),verticalAlignment=Alignment.CenterVertically) {
                    Action(stringResource(R.string.previous),Icons.Rounded.SkipPrevious){s.move(-1)}
                    if(v!=null){
                        Action(stringResource(R.string.go_back_10_seconds),Icons.Rounded.Replay10){v.seek(v.pos-10);d.touch++}
                        FilledIconButton({s.paused=!s.paused;d.touch++},Modifier.size(52.dp)) {
                            Icon(if(s.paused) Icons.Rounded.PlayArrow else Icons.Rounded.Pause,if(s.paused)stringResource(R.string.play) else stringResource(R.string.pause))
                        }
                        Action(stringResource(R.string.skip_forward_10_seconds),Icons.Rounded.Forward10){v.seek(v.pos+10);d.touch++}
                        if(s.paused) Action(stringResource(R.string.step_forward_one_frame),Icons.Rounded.SlowMotionVideo){v.step();d.touch++}
                    }else{
                        Action(stringResource(R.string.decrease_zoom),Icons.Rounded.ZoomOut){d.scale=(d.scale/1.5f).coerceAtLeast(1f);d.pan=androidx.compose.ui.geometry.Offset.Zero;d.touch++}
                        TextButton({d.reset();d.touch++}){Text((d.scale*100).toInt().toString()+"%")}
                        Action(stringResource(R.string.increase_zoom),Icons.Rounded.ZoomIn){d.scale=(d.scale*1.5f).coerceAtMost(8f);d.touch++}
                    }
                    Action(stringResource(R.string.next),Icons.Rounded.SkipNext){s.move(1)}
                    Action(stringResource(R.string.slideshow),Icons.Rounded.Slideshow,s.auto){s.panel="slides"}
                }
            }
        }
        if(d.locked) Box(Modifier.align(Alignment.TopEnd).safeDrawingPadding().background(Ink,RoundedCornerShape(24.dp))){
            Action(stringResource(R.string.unlock_gestures),Icons.Rounded.Lock,true){d.locked=false;d.controls=true;d.touch++}
        }
        if(failed || v?.error==true){
            Column(Modifier.align(Alignment.Center).background(Ink,RoundedCornerShape(16.dp)).padding(18.dp)) {
                Text(stringResource(R.string.could_not_open_this_file))
                Button({s.open(m)}){Text(stringResource(R.string.try_again))}
                TextButton({s.open(null)}){Text(stringResource(R.string.back_to_gallery))}
            }
        }else if(!ready) CircularProgressIndicator(Modifier.align(Alignment.Center))
        if(d.feedback.isNotBlank()) Text(d.feedback,Modifier.align(Alignment.Center)
            .background(Ink.copy(.9f),RoundedCornerShape(18.dp)).padding(18.dp),fontSize=20.sp)
    }
    if(s.panel=="options") Options(s,m,d,v)
    if(v!=null && ready) Captions(s,m,v)
}

@Composable
fun Options(s:Session,m:Media,d:Display,v:Video?) {
    Sheet(s,stringResource(R.string.options)) {
        Column(Modifier.verticalScroll(rememberScrollState()),verticalArrangement=Arrangement.spacedBy(8.dp)) {
            Text(m.name,color=Sea)
            Text(listOf(stringResource(m.kindLabel),m.codec,m.folder,"%.1f MB".format(m.bytes/1048576.0)).filter{it.isNotBlank()}.joinToString("   ·   "),color=Dim)
            val aspects=listOf(stringResource(R.string.fit),stringResource(R.string.fill),stringResource(R.string.stretch),stringResource(R.string.original))
            Choice(aspects,aspects[d.aspect]){d.aspect=aspects.indexOf(it)}
            if(v!=null){
                Text(stringResource(R.string.speed),color=Dim)
                val rates=listOf(.25,.5,.75,1.0,1.25,1.5,1.75,2.0,2.5,3.0,3.5,4.0)
                fun rate(n:Double)=java.text.DecimalFormat("0.##").format(n)+"×"
                Choice(rates.map(::rate),rate(s.speed)){value->
                    s.speed=rates.first{rate(it)==value};v.speed(s.speed)
                }
                Row(Modifier.horizontalScroll(rememberScrollState())) {
                    listOf(-30,-10,-5,5,10,30).forEach { delta->
                        TextButton({v.seek(v.pos+delta);s.panel=""}){Text((if(delta>0)"+" else "")+"$delta s")}
                    }
                }
                Text(stringResource(R.string.volume)+"  ·  ${(s.volume*100).toInt()}%",color=Dim)
                Slider(s.volume,{s.volume=it;v.volume(it)})
                Text(stringResource(R.string.brightness),color=Dim)
                Slider(if(s.brightness<0).55f else s.brightness,{s.brightness=it},valueRange=.02f..1f)
                Row(verticalAlignment=Alignment.CenterVertically) {
                    Checkbox(s.loop,{s.loop=it})
                    Text(if(s.auto)stringResource(R.string.repeat_video_in_slideshow) else stringResource(R.string.repeat_video))
                }
                for(type in listOf("audio","sub")){
                    val tracks=v.tracks.filter{it.type==type}
                    Text(if(type=="audio")stringResource(R.string.audio) else stringResource(R.string.subtitles),color=Dim)
                    if(type=="sub") FilledTonalButton({s.panel="captions"},enabled=v.loaded){
                        Icon(Icons.Rounded.Subtitles,null)
                        Spacer(Modifier.width(8.dp))
                        Text(stringResource(R.string.cap_create))
                    }
                    if(tracks.isEmpty()) Text(stringResource(R.string.no_tracks_available))
                    else {
                        val options=(if(type=="sub")listOf(Track(type,-1,stringResource(R.string.disabled))) else emptyList())+tracks
                        options.forEach { track ->
                            val chosen=track.id==if(type=="audio")v.audio else v.sub
                            Row(Modifier.fillMaxWidth().clickable{v.select(type,track.id)},verticalAlignment=Alignment.CenterVertically) {
                                RadioButton(chosen,{v.select(type,track.id)})
                                Text(track.label)
                            }
                        }
                    }
                }
            }else{
                Row {
                    Action(stringResource(R.string.rotate_90_degrees),Icons.AutoMirrored.Rounded.RotateRight){d.rotation=(d.rotation+90)%360;s.panel=""}
                    Action(stringResource(R.string.mirror_horizontally),Icons.Rounded.Flip,d.flipX){d.flipX=!d.flipX;s.panel=""}
                    Action(stringResource(R.string.mirror_vertically),Icons.Rounded.SwapVert,d.flipY){d.flipY=!d.flipY;s.panel=""}
                    TextButton({d.reset();s.panel=""}){Text(stringResource(R.string.reset))}
                }
            }
            HorizontalDivider()
            TextButton({s.panel="slides"}){Text(stringResource(R.string.automatic_slideshow))}
            TextButton({d.locked=true;d.controls=false;s.panel=""}){Text(stringResource(R.string.lock_gestures))}
        }
    }
}
