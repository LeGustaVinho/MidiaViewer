package br.local.midiaviewer

import android.graphics.drawable.Animatable
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import kotlinx.coroutines.runBlocking
import org.junit.Assert.*
import org.junit.Assume.assumeNotNull
import org.junit.Test
import org.junit.runner.RunWith

@RunWith(AndroidJUnit4::class)
class WifiTest {
    @Test fun streamFixtures() {
        val input = InstrumentationRegistry.getArguments().getString("testServer")
        assumeNotNull(input)
        val base = requireNotNull(endpoint(input!!))
        require(base.endsWith(":48766"))
        val context = InstrumentationRegistry.getInstrumentation().targetContext
        val compatibility = Compatibility(context)
        val session = Session().apply { this.base = base }
        runBlocking {
            while (!session.receivedAll) {
                val page = requireNotNull(Stream.page(base,session.version,session.cursor,false))
                session.accept(page)
                session.append(page.items.filter { compatibility.supported(it) == true },page.items.size)
            }
            assertEquals(listOf("frame.png","movie.mp4","loop.gif","short.mkv"), session.visible.map { it.name })
            for (m in session.visible) {
                assertEquals("",m.folder)
                assertNotNull(m.name, Stream.thumbnail(session.url(m,true),context))
                if (m.video) {
                    assertTrue(m.name, compatibility.probe(session.url(m)))
                } else {
                    val image = Stream.image(session.url(m),context)
                    assertEquals(m.name, m.ext=="gif", image is Animatable)
                    assertEquals(m.width,image.intrinsicWidth)
                    assertEquals(m.height,image.intrinsicHeight)
                }
            }
            assertEquals(409, Stream.stopSharing(base,"obsolete"))
            assertEquals(204, Stream.stopSharing(base,session.version))
        }
    }
}
