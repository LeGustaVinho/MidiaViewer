package br.local.midiaviewer

import android.content.Context
import android.graphics.ImageDecoder
import dev.jdtech.mpv.MPVLib
import kotlinx.coroutines.*

// MediaInfo names do not necessarily match FFmpeg decoder names.
internal class Compatibility(private val context:Context) {
    private val known = mapOf(
        "AVC" to "h264", "HEVC" to "hevc", "AV1" to "av1", "VP9" to "vp9", "VP8" to "vp8",
        "MPEG-4 Visual" to "mpeg4", "JPEG" to "mjpeg", "ProRes" to "prores", "FFV1" to "ffv1"
    )
    private val decoders by lazy {
        val mpv = engine()
        try {
            val count = mpv.getPropertyInt("decoder-list/count") ?: 0
            (0 until count).mapNotNull { mpv.getPropertyString("decoder-list/$it/codec") }.toSet()
        } finally { mpv.destroy() }
    }

    private fun engine(): MPVLib {
        val mpv=checkNotNull(MPVLib.create(context.applicationContext))
        mpv.requestLogMessages("no")
        mapOf("config" to "no", "vo" to "null", "ao" to "null", "pause" to "yes",
            "load-scripts" to "no", "ytdl" to "no", "network-timeout" to "3",
            "sub-auto" to "no","audio-file-auto" to "no", "idle" to "yes").forEach { (k,v) ->
            mpv.setOptionString(k,v)
        }
        mpv.init()
        return mpv
    }

    fun supported(m:Media): Boolean? {
        if (!m.video) return m.bytes in 1..MAX_IMAGE_BYTES && when (m.ext) {
            "tiff","tif" -> false
            "avif" -> ImageDecoder.isMimeTypeSupported("image/avif")
            "heic","heif" -> ImageDecoder.isMimeTypeSupported("image/heif")
            else -> true
        }
        val codec=known[m.codec] ?: return null
        return if(decoders.isEmpty()) null else codec in decoders
    }

    // A transport failure must not blacklist the item. Only reject a confirmed bad format.
    suspend fun probe(url:String):Boolean = withContext(Dispatchers.IO) {
        val mpv=engine()
        val result=CompletableDeferred<Boolean>()
        val observer=object:MPVLib.EventObserver {
            override fun event(eventId:Int) {
                if(eventId==MPVLib.MpvEvent.MPV_EVENT_FILE_LOADED) result.complete(true)
            }
            override fun eventEndFile(reason:Int,error:Int) {
                if(reason==MPVLib.MpvEndFileReason.MPV_END_FILE_REASON_ERROR)
                    result.complete(error !in listOf(-16,-17,-18))
            }
        }
        try {
            mpv.addObserver(observer)
            mpv.command(arrayOf("loadfile",url))
            withTimeoutOrNull(4000){result.await()} ?: true
        } finally {
            mpv.removeObserver(observer)
            mpv.destroy()
        }
    }
}
