package br.local.midiaviewer

import android.content.res.Configuration
import android.os.LocaleList
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith

@RunWith(AndroidJUnit4::class)
class LanguageTest {
    private fun checkLanguage(tags: String, connect: String, videos: String, stop: String) {
        val app = InstrumentationRegistry.getInstrumentation().targetContext
        val config = Configuration(app.resources.configuration)
        config.setLocales(LocaleList.forLanguageTags(tags))
        val localized = app.createConfigurationContext(config).withViewerLanguage()
        assertEquals(tags, connect, localized.getString(R.string.connect))
        assertEquals(tags, videos, localized.getString(FilterKind.VIDEOS.label))
        assertEquals(tags, stop, localized.getString(R.string.stop_on_pc))
        val items = when (tags.substringBefore("-")) {
            "es" -> "elemento" to "elementos"
            "en" -> "item" to "items"
            else -> "item" to "itens"
        }
        assertEquals(tags, "1 "+items.first, localized.resources.getQuantityString(R.plurals.item_count,1,1))
        assertEquals(tags, "2 "+items.second, localized.resources.getQuantityString(R.plurals.item_count,2,2))
        assertTrue(localized.getString(R.string.all_devices_will_disconnect_from_to_share,
            "192.168.1.2:48765").contains("192.168.1.2:48765"))
    }

    @Test fun portuguese() {
        for (tags in listOf("pt-BR","pt-PT","pt-BR,en-US"))
            checkLanguage(tags,"Conectar","Vídeos","Parar no PC")
    }
    @Test fun english() {
        for (tags in listOf("en-GB","en-US,pt-BR"))
            checkLanguage(tags,"Connect","Videos","Stop on PC")
    }
    @Test fun spanish() {
        for (tags in listOf("es-ES","es-MX,en-US"))
            checkLanguage(tags,"Conectar","Vídeos","Detener en el PC")
    }
    @Test fun defaultLanguage() = checkLanguage("ja-JP","Conectar","Vídeos","Parar no PC")

    @Test fun firstSupportedPreference() {
        val app = InstrumentationRegistry.getInstrumentation().targetContext
        val config = Configuration(app.resources.configuration)
        config.setLocales(LocaleList.forLanguageTags("ja-JP,es-AR,en-US"))
        val localized = app.createConfigurationContext(config).withViewerLanguage()
        assertEquals("Detener en el PC",localized.getString(R.string.stop_on_pc))
        assertEquals("es",localized.resources.configuration.locales[0].language)
    }
}
