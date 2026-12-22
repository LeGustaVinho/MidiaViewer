package br.local.midiaviewer

import android.app.ActivityManager
import android.graphics.drawable.Animatable
import android.graphics.drawable.Drawable
import android.widget.ImageView
import androidx.activity.ComponentActivity
import androidx.compose.foundation.*
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.*
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.*
import androidx.compose.material.icons.rounded.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.*
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.Layout
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.*
import androidx.compose.ui.viewinterop.AndroidView
import androidx.lifecycle.compose.LifecycleResumeEffect
import kotlinx.coroutines.*
import kotlin.math.*

internal class MosaicSlot(val number:Int, initial:Media, volume:Float) {
    var file by mutableStateOf(initial)
    var generation by mutableIntStateOf(0)
    var level by mutableFloatStateOf(volume)
    var muted by mutableStateOf(false)
    var held by mutableStateOf(false)
    val gain get() = if(muted) 0f else level
}

// Each assignment reserves its file before the next completion is handled.
internal class MosaicState(private val count:Int, private val volume:Float) {
    val slots = mutableStateListOf<MosaicSlot>()
    private val failed = mutableSetOf<String>()
    private var files = listOf<Media>()
    private var cursor = 0
    private fun next():Media? {
        val busy = slots.mapTo(mutableSetOf()) { it.file.key }
        repeat(files.size) {
            val m=files[cursor]
            cursor=(cursor+1)%files.size
            if (m.key !in busy && m.key !in failed) return m
        }
        return null
    }
    fun update(queue:List<Media>, start:Media?) {
        val first=files.getOrNull(cursor)?.key ?: start?.key
        val keys=queue.mapTo(mutableSetOf()){it.key}
        failed.retainAll(keys)
        files=queue
        cursor=queue.indexOfFirst { it.key==first }.coerceAtLeast(0)
        for(slot in slots.toList()) if(slot.file.key !in keys) replace(slot,false)
        while(slots.size<count) {
            val file=next() ?: break
            val number=(1..count).first { n->slots.none { it.number==n } }
            slots.add(MosaicSlot(number,file,volume))
        }
    }
    fun finish(slot:MosaicSlot,generation:Int,mode:VideoEnd,error:Boolean=false) {
        if(slot !in slots || generation!=slot.generation) return
        when {
            error || !slot.file.video || mode==VideoEnd.NEXT -> advance(slot,generation,error)
            mode==VideoEnd.REPEAT -> replay(slot)
            else -> slot.held=true
        }
    }
    fun replay(slot:MosaicSlot) {
        slot.held=false
        slot.generation++
    }
    fun advance(slot:MosaicSlot, generation:Int, error:Boolean=false) {
        if(slot !in slots || generation!=slot.generation) return
        if(error) failed.add(slot.file.key)
        replace(slot,!error)
    }
    private fun replace(slot:MosaicSlot, repeatIfBusy:Boolean) {
        val replacement=next()
        slot.held=false
        slot.generation++
        if(replacement!=null) slot.file=replacement
        else if(!repeatIfBusy) slots.remove(slot)
    }
}

@Composable
internal fun MosaicDialog(s:Session,activity:ComponentActivity) {
    val limit=remember {
        val info=ActivityManager.MemoryInfo()
        activity.getSystemService(ActivityManager::class.java).getMemoryInfo(info)
        (info.totalMem / (512L shl 20)).toInt().coerceIn(2,24)
    }
    var value by remember { mutableStateOf(s.requested.coerceIn(2,limit).toString()) }
    val count=value.toIntOrNull() ?: 0
    var end by remember { mutableStateOf(s.mosaicEnd) }
    AlertDialog(onDismissRequest={s.panel=""}, title={Text(stringResource(R.string.mosaic))},
        text={
            Column(Modifier.verticalScroll(rememberScrollState())) {
                EntryField(value,stringResource(R.string.mosaic_count),numeric=true){value=it}
                Text(stringResource(R.string.mosaic_range,limit),color=Dim)
                VideoEndChoices(end){end=it}
            }
        },
        confirmButton={Button({
            s.mosaicEnd=end
            s.requested=count
            s.mosaic=count
            s.panel=""
        },enabled=count in 2..limit && s.queue.isNotEmpty()){Text(stringResource(R.string.start))}},
        dismissButton={TextButton({s.panel=""}){Text(stringResource(R.string.cancel))}})
}

@Composable
internal fun Mosaic(s:Session, activity:ComponentActivity) {
    val board=remember(s.mosaic){MosaicState(s.mosaic,s.volume)}
    var focus by remember { mutableStateOf<MosaicSlot?>(null) }
    var fill by remember { mutableStateOf(true) }
    var controls by remember { mutableStateOf(true) }
    var interaction by remember { mutableIntStateOf(0) }
    var paused by remember { mutableStateOf(false) }
    var foreground by remember { mutableStateOf(false) }
    val selected=focus?.takeIf { it in board.slots } ?: board.slots.firstOrNull()
    LaunchedEffect(s.queue) { board.update(s.queue,s.item) }
    LaunchedEffect(interaction,paused,controls) {
        if(controls && !paused) { delay(3250);controls=false }
    }
    DisposableEffect(Unit) {
        val view=activity.window.decorView
        view.keepScreenOn=true
        onDispose { view.keepScreenOn=false }
    }
    LifecycleResumeEffect(Unit) {
        foreground=true
        onPauseOrDispose { foreground=false }
    }
    Box(Modifier.fillMaxSize().background(Color.Black)) {
        // A single layout preserves slot composition and decoder state on rotation and reflow.
        Layout(modifier=Modifier.fillMaxSize(),content={
            board.slots.forEach { slot ->
                key(slot) {
                    val highlighted=controls && selected===slot
                    Box(Modifier.padding(1.dp).border(2.dp,if(highlighted) Sea else Color.Transparent)
                        .pointerInput(slot,selected) {
                            detectTapGestures {
                                controls=selected!==slot || !controls
                                focus=slot
                                interaction++
                            }
                        }) {
                        val generation=slot.generation
                        key(generation) {
                            TileMedia(activity,s,slot,foreground && !paused && !slot.held,fill) { error ->
                                board.finish(slot,generation,s.mosaicEnd,error)
                            }
                        }
                    }
                }
            }
        }) { children,c ->
            val ratios=board.slots.map { slot ->
                val m=slot.file
                if(m.width>0 && m.height>0) m.width.toDouble()/m.height else 1.0
            }
            val rects=mosaicLayout(c.maxWidth,c.maxHeight,ratios)
            val cells=children.mapIndexed { i,child ->
                val r=rects[i]
                child.measure(Constraints.fixed(r.width,r.height))
            }
            layout(c.maxWidth,c.maxHeight){
                cells.forEachIndexed { i,cell -> cell.place(rects[i].left,rects[i].top) }
            }
        }
        if(selected==null) Text(stringResource(R.string.no_supported_media),Modifier.align(Alignment.Center),color=Dim)
        if(controls || selected==null) {
            Row(Modifier.fillMaxWidth().background(Ink.copy(.88f)).statusBarsPadding().displayCutoutPadding().padding(horizontal=6.dp),
                verticalAlignment=Alignment.CenterVertically) {
                Action(stringResource(R.string.close),Icons.AutoMirrored.Rounded.ArrowBack){s.mosaic=0}
                Text("${board.slots.size} / ${s.mosaic}   ·   "+(selected?.file?.name ?: ""),
                    Modifier.weight(1f),maxLines=1,overflow=TextOverflow.Ellipsis)
                TextButton({fill=!fill; interaction++}) {
                    Text(stringResource(if(fill) R.string.fit else R.string.fill))
                }
                Action(stringResource(if(paused)R.string.play else R.string.pause),
                    if(paused)Icons.Rounded.PlayArrow else Icons.Rounded.Pause){paused=!paused}
            }
            if(selected!=null) Row(Modifier.align(Alignment.BottomCenter).fillMaxWidth().background(Ink.copy(.9f))
                .navigationBarsPadding().displayCutoutPadding().padding(horizontal=12.dp),verticalAlignment=Alignment.CenterVertically) {
                Text("#${selected.number}",color=Sea)
                Action(stringResource(R.string.mosaic_mute),if(selected.muted) Icons.AutoMirrored.Rounded.VolumeOff else Icons.AutoMirrored.Rounded.VolumeUp) {
                    selected.muted=!selected.muted
                    interaction++
                }
                Slider(selected.level,{selected.level=it;selected.muted=false;interaction++},Modifier.weight(1f))
                Text("${(selected.gain*100).roundToInt()}%",Modifier.padding(start=8.dp))
                if(selected.held) Action(stringResource(R.string.repeat_video),Icons.Rounded.Replay) {
                    interaction++
                    board.replay(selected)
                }
                Action(stringResource(R.string.next),Icons.Rounded.SkipNext) {
                    interaction++
                    board.advance(selected,selected.generation)
                }
            }
        }
    }
}

@Composable
private fun TileMedia(activity:ComponentActivity,source:Session,slot:MosaicSlot,running:Boolean,fill:Boolean,finish:(Boolean)->Unit) {
    val m=slot.file
    if(m.video) {
        // A private session keeps seeks, end events and volume independent.
        val local=remember { Session().apply {
            base=source.base
            version=source.version
            item=m
            speed=source.speed
            volume=slot.gain
        } }
        val video=remember { runCatching { Video(activity,local,m){finish(false)} }.getOrNull() }
        DisposableEffect(video){onDispose { video?.release() }}
        if(video==null) { LaunchedEffect(Unit){finish(true)};return }
        AndroidView(factory={video.view(it)},modifier=Modifier.fillMaxSize())
        LaunchedEffect(fill,video.loaded) {video.aspect(if(fill) 1 else 0)}
        LaunchedEffect(running) {video.pause(!running)}
        LaunchedEffect(slot.gain) { local.volume=slot.gain;video.volume(slot.gain) }
        LaunchedEffect(video.error,local.item,running) {
            if(video.error || local.item==null) finish(true)
            else if(running) while(isActive){delay(150);video.tick()}
        }
    } else {
        var image by remember { mutableStateOf<Drawable?>(null) }
        LaunchedEffect(Unit) {
            try {
                val edge=(max(activity.resources.displayMetrics.widthPixels,activity.resources.displayMetrics.heightPixels) /
                    sqrt(source.mosaic.toDouble())).toInt().coerceIn(640,2560)
                image=Stream.image(source.url(m),activity,edge)
            } catch(e:CancellationException){throw e}
              catch(_:Exception){finish(true)}
        }
        DisposableEffect(image,running) {
            val animation=image as? Animatable
            if(running) animation?.start()
            onDispose { animation?.stop() }
        }
        AndroidView(factory={ImageView(it)}, update={
            it.scaleType=if(fill) ImageView.ScaleType.CENTER_CROP else ImageView.ScaleType.FIT_CENTER
            it.setImageDrawable(image)
        },modifier=Modifier.fillMaxSize())
        LaunchedEffect(image,running) {
            if(image!=null && running) {delay((source.interval*1000).toLong());finish(false)}
        }
    }
}
