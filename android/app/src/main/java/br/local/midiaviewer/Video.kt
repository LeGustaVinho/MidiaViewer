package br.local.midiaviewer

import android.content.Context
import androidx.core.net.toUri
import android.os.Handler
import android.os.Looper
import android.view.SurfaceHolder
import android.view.SurfaceView
import androidx.compose.runtime.*
import dev.jdtech.mpv.MPVLib

data class Track(val type:String, val id:Int, val label:String)

class Video(private val context: Context, val s:Session, val m:Media, private val onFinished:(() -> Unit)? = null) : SurfaceHolder.Callback, MPVLib.EventObserver {
    private val engine=checkNotNull(MPVLib.create(context))
    private var descriptor:android.os.ParcelFileDescriptor?=null
    private val main=Handler(Looper.getMainLooper())
    private val generation=s.epoch
    private var active=true
    private var attached=false
    private var opened=false
    private var ended=false
    private var heldAtEnd=false
    private var shouldPause=true
    var loaded by mutableStateOf(false)
    var error by mutableStateOf(false)
    var pos by mutableDoubleStateOf(s.resume)
    var duration by mutableDoubleStateOf(m.duration/1000.0)
    var tracks by mutableStateOf(emptyList<Track>())
    var audio by mutableIntStateOf(-1)
    var sub by mutableIntStateOf(-1)

    init {
        engine.requestLogMessages("warn")
        mapOf("vo" to "gpu","gpu-context" to "android","opengl-es" to "yes",
            "hwdec" to "mediacodec-copy","ao" to "audiotrack,opensles",
            "idle" to "yes","keep-open" to "yes","force-window" to "no",
            "config" to "no","osc" to "no","load-scripts" to "no","ytdl" to "no",
            "sub-auto" to "no","audio-file-auto" to "no","load-unsafe-playlists" to "no",
            "network-timeout" to "6","demuxer-max-bytes" to "32MiB","cache" to "yes",
            "osd-level" to "0","tls-verify" to "yes"
        ).forEach { (key,value) -> engine.setOptionString(key,value) }
        engine.init()
        engine.addObserver(this)
    }

    fun view(context: Context) = SurfaceView(context).apply { holder.addCallback(this@Video) }

    override fun surfaceCreated(holder:SurfaceHolder) {
        if (!active) return
        engine.attachSurface(holder.surface)
        attached=true
        engine.setPropertyString("vo","gpu")
        if (!opened) {
            opened=true
            engine.setPropertyBoolean("pause",shouldPause)
            try {
                // mpv borrows this descriptor until the player is destroyed.
                val source=m.localUri?.let {
                    val file=checkNotNull(context.contentResolver.openFileDescriptor(it.toUri(),"r"))
                    descriptor=file
                    "fd://"+file.fd
                } ?: s.url(m)
                volume(s.volume)
                engine.command(arrayOf("loadfile",source,"replace"))
            } catch (_:Exception) { error=true }
        }
    }
    override fun surfaceChanged(holder:SurfaceHolder,format:Int,w:Int,h:Int) {
        if(active) engine.setPropertyString("android-surface-size","${w}x$h")
    }
    override fun surfaceDestroyed(holder:SurfaceHolder) { detach() }
    private fun detach() {
        if (!attached) return
        attached=false
        engine.setPropertyString("vo","null")
        engine.detachSurface()
    }
    fun release() {
        if(!active)return
        active=false
        engine.removeObserver(this)
        detach()
        engine.destroy()
        descriptor?.close()
        descriptor=null
    }
    private fun post(action:()->Unit) {
        main.post { if(active && generation==s.epoch) action() }
    }
    private fun refreshTracks() {
            tracks=List(engine.getPropertyInt("track-list/count") ?: 0) {
                val path="track-list/$it/"
                val id=engine.getPropertyInt(path+"id") ?: it
                Track(engine.getPropertyString(path+"type") ?: "",id,
                    listOfNotNull(engine.getPropertyString(path+"title"),engine.getPropertyString(path+"lang"))
                        .joinToString(" · ").ifBlank { context.getString(R.string.track,id) })
            }
            audio=engine.getPropertyInt("aid") ?: -1
            sub=engine.getPropertyInt("sid") ?: -1
    }
    fun loadCaption(url:String,name:String) {
        if(!active || generation!=s.epoch)return
        engine.command(arrayOf("sub-add",url,"select",name))
        refreshTracks()
        main.postDelayed({
            if(active && generation==s.epoch) {
                refreshTracks()
                if(tracks.none { it.type=="sub" && it.label.startsWith(name) }) s.message=R.string.cap_error_load
            }
        }, 1200)
    }
    override fun event(eventId:Int) {
        if(eventId==MPVLib.MpvEvent.MPV_EVENT_FILE_LOADED) post {
            loaded=true
            duration=engine.getPropertyDouble("duration") ?: duration
            refreshTracks()
            if (tracks.none { it.type=="video" }) { s.incompatible(m);return@post }
            speed(s.speed);volume(s.volume)
            if (s.resume>0) seek(s.resume)
            pause(shouldPause || s.paused || s.panel.isNotEmpty())
        }
    }
    override fun eventEndFile(reason:Int,error:Int) {
        if(reason==MPVLib.MpvEndFileReason.MPV_END_FILE_REASON_ERROR) post {
            if(error in listOf(-16,-17,-18)) s.incompatible(m) else this.error=true
        }
    }
    fun select(type:String,id:Int) {
        val aid=type=="audio"
        engine.setPropertyString(if(aid)"aid" else "sid",if(id<0)"no" else "$id")
        if(aid) audio=id else sub=id
    }
    fun pause(value:Boolean) {
        shouldPause=value
        if(active && !value && heldAtEnd) seek(0.0)
        if(active)engine.setPropertyBoolean("pause",value)
    }
    fun speed(value:Double){if(active)engine.setPropertyDouble("speed",value)}
    fun volume(value:Float){if(active)engine.setPropertyDouble("volume",value*100.0)}
    fun subtitlesAboveControls(shown:Boolean){
        if(active) engine.setPropertyInt("sub-pos",if(shown) 77 else 96)
    }
    fun aspect(mode:Int) {
        if (!active) return
        engine.setPropertyDouble("panscan",if(mode==1)1.0 else 0.0)
        engine.setPropertyBoolean("keepaspect",mode!=2)
        engine.setPropertyString("video-unscaled",if(mode==3)"yes" else "no")
    }
    fun seek(seconds:Double) {
        if (!active || !loaded) return
        heldAtEnd=false
        pos=seconds.coerceIn(0.0,duration)
        engine.command(arrayOf("seek",pos.toString(),"absolute+exact"))
        s.resume=pos
    }
    fun step(){
        if(!active || !loaded) return
        s.paused=true;pause(true)
        engine.command(arrayOf("frame-step","1","mute"))
    }
    fun tick() {
        if (!active || !loaded || generation!=s.epoch) return
        pos=engine.getPropertyDouble("time-pos") ?: pos
        s.resume=pos
        if(duration<=0) duration=engine.getPropertyDouble("duration") ?: 0.0
        val end=engine.getPropertyBoolean("eof-reached")==true
        if (end && !ended && !s.paused && s.panel=="") {
            ended=true
            when {
                onFinished!=null -> onFinished.invoke()
                s.currentEnd==VideoEnd.REPEAT -> {seek(0.0);pause(false)}
                s.currentEnd==VideoEnd.NEXT -> s.move(1)
                else -> {
                    // keep-open leaves mpv on the final decoded frame until the user seeks or plays.
                    heldAtEnd=true
                    s.paused=true
                    pause(true)
                }
            }
        }
        if(!end)ended=false
    }
}
