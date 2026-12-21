package br.local.midiaviewer

import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import dev.jdtech.mpv.MPVLib
import kotlinx.coroutines.*
import org.junit.Assert.*
import org.junit.Assume.assumeTrue
import org.junit.Test
import org.junit.runner.RunWith

@RunWith(AndroidJUnit4::class)
class CaptionTest {
    // adb reverse tcp:48769 tcp:48769 against the disposable --captions --phone fixture.
    @Test fun translateAndAttach() {
        assumeTrue(InstrumentationRegistry.getArguments().getString("captions")=="true")
        val base="http://127.0.0.1:48769"
        val context=InstrumentationRegistry.getInstrumentation().targetContext
        runBlocking {
            val page=requireNotNull(Stream.page(base,"",0,false))
            val item=page.items.single()
            val root="$base/v1/subtitles/${page.version}/${item.id}"
            val catalog=Stream.caption("$root/sources")
            assertEquals("high", catalog.getJSONArray("quality").getString(0))
            assertEquals("fast", catalog.getJSONArray("quality").getString(1))
            val reviewers=catalog.getJSONArray("reviewers")
            assertEquals(listOf("qwen","deepseek"),(0 until reviewers.length()).map { reviewers.getString(it) })
            val sources=catalog.getJSONArray("sources")
            val key=(0 until sources.length()).map {sources.getJSONObject(it)}
                .single {it.getString("kind")=="srt"}.getString("key")
            val job=Stream.caption("$root/start?source=$key&from=en&to=pt&quality=high&reviewer=deepseek",true).getString("job")
            withTimeout(150000) {
                while(true) {
                    val status=Stream.caption("$root/$job/status")
                    if(status.getBoolean("finished")) {
                        assertEquals("done",status.getString("stage"))
                        break
                    }
                    delay(300)
                }
            }
            val mpv=checkNotNull(MPVLib.create(context))
            try {
                mapOf("ao" to "null","vo" to "null","pause" to "yes","sub-auto" to "no",
                    "config" to "no","idle" to "yes").forEach{(k,v)->mpv.setOptionString(k,v)}
                mpv.init()
                mpv.command(arrayOf("loadfile","$base/v1/media/${page.version}/${item.id}"))
                withTimeout(9000){while(mpv.getPropertyDouble("duration")==null)delay(100)}
                val count=mpv.getPropertyInt("track-list/count")!!
                mpv.command(arrayOf("sub-add","$root/$job/caption.srt","select","Português"))
                withTimeout(9000){while(mpv.getPropertyInt("track-list/count")==count)delay(100)}
                assertEquals("Português",mpv.getPropertyString("track-list/$count/title"))
                assertEquals(mpv.getPropertyInt("track-list/$count/id"),mpv.getPropertyInt("sid"))
            } finally {
                mpv.destroy()
                Stream.stopSharing(base,page.version)
            }
        }
    }
}
