package br.local.midiaviewer

import android.content.Context
import androidx.core.net.toUri
import android.net.nsd.NsdManager
import android.net.nsd.NsdServiceInfo
import android.os.Build
import android.graphics.*
import android.graphics.drawable.Drawable
import android.util.LruCache
import kotlinx.coroutines.*
import kotlinx.coroutines.channels.awaitClose
import kotlinx.coroutines.flow.callbackFlow
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.RequestBody.Companion.toRequestBody
import org.json.JSONObject
import java.io.IOException
import java.net.Inet4Address
import java.net.Proxy
import java.nio.ByteBuffer
import java.util.concurrent.TimeUnit

const val MAX_IMAGE_BYTES = 128L * 1024 * 1024

fun endpoint(input: String): String? {
    val address = input.trim().removePrefix("http://").trimEnd('/')
    val host = address.substringBefore(':')
    val port = address.substringAfter(':', "48765").toIntOrNull() ?: return null
    val a = host.split('.').map { it.toIntOrNull() ?: return null }
    if (a.size != 4 || a.any { it !in 0..255 } || port !in 1..65535 || a.joinToString(".") != host) return null
    if (!(a[0] == 10 || a[0] == 172 && a[1] in 16..31 || a[0] == 192 && a[1] == 168 ||
        (host == "127.0.0.1" && port == 48765))) return null
    return "http://$host:$port"
}

@Suppress("DEPRECATION")
fun discover(context: Context) = callbackFlow {
    val nsd = context.getSystemService(NsdManager::class.java)
    val listener = object : NsdManager.DiscoveryListener {
        override fun onDiscoveryStarted(type: String) {}
        override fun onDiscoveryStopped(type: String) {}
        override fun onStopDiscoveryFailed(type: String, error: Int) {}
        override fun onStartDiscoveryFailed(type: String, error: Int) { close() }
        override fun onServiceLost(service: NsdServiceInfo) {}
        override fun onServiceFound(info: NsdServiceInfo) {
            runCatching {
                nsd.resolveService(info, object : NsdManager.ResolveListener {
                    override fun onResolveFailed(info: NsdServiceInfo, error: Int) {}
                    override fun onServiceResolved(info: NsdServiceInfo) {
                        val ip = if (Build.VERSION.SDK_INT >= 34) info.hostAddresses.firstOrNull { it is Inet4Address }
                            else info.host
                        if (ip is Inet4Address) endpoint("${ip.hostAddress}:${info.port}")?.let { trySend(it) }
                    }
                })
            }
        }
    }
    runCatching { nsd.discoverServices("_midiaviewer._tcp.", NsdManager.PROTOCOL_DNS_SD, listener) }
        .onFailure { close() }
    awaitClose { runCatching { nsd.stopServiceDiscovery(listener) } }
}

data class Page(val version: String, val cursor: Int, val next: Int, val complete: Boolean, val items: List<Media>)

object Stream {
    private val client = OkHttpClient.Builder().proxy(Proxy.NO_PROXY).followRedirects(false)
        .connectTimeout(3, TimeUnit.SECONDS).readTimeout(7, TimeUnit.SECONDS).build()
    private val thumbs = object : LruCache<String, Bitmap>(32*1024*1024) {
        override fun sizeOf(key: String, value: Bitmap) = value.allocationByteCount
    }
    @OptIn(ExperimentalCoroutinesApi::class)
    private val thumbJobs = Dispatchers.IO.limitedParallelism(4)
    fun clear() { thumbs.evictAll(); client.dispatcher.cancelAll() }
    private val captions = client.newBuilder().readTimeout(25, TimeUnit.SECONDS).build()
    suspend fun caption(url:String, post:Boolean=false):JSONObject = withContext(Dispatchers.IO) {
        val request = Request.Builder().url(url)
        if (post) request.post(ByteArray(0).toRequestBody())
        captions.newCall(request.build()).execute().use { response ->
            if (!response.isSuccessful) throw IOException("HTTP ${response.code}")
            if (response.code==204) return@withContext JSONObject()
            val body = response.body?.source() ?: throw IOException()
            if (body.request(1024L*1024+1)) throw IOException()
            JSONObject(body.readUtf8())
        }
    }
    suspend fun stopSharing(base:String, version:String):Int = withContext(Dispatchers.IO) {
        val request = Request.Builder().url("$base/v1/sharing/stop")
            .header("X-MidiaViewer-Version", version)
            .post(ByteArray(0).toRequestBody()).build()
        client.newCall(request).execute().use { it.code }
    }
    private fun get(url: String, limit: Long): ByteArray {
        val call = client.newCall(Request.Builder().url(url).build())
        call.execute().use { response ->
            if (!response.isSuccessful) throw IOException("HTTP ${response.code}")
            val body = response.body ?: throw IOException()
            if (body.contentLength() > limit) throw IOException("Mídia grande demais")
            val source = body.source()
            if (source.request(limit + 1)) throw IOException("Resposta muito grande")
            return source.readByteArray()
        }
    }
    suspend fun page(base: String, version: String, cursor: Int, complete: Boolean): Page? = withContext(Dispatchers.IO) {
        val url = "$base/v1/catalog?version=$version&cursor=$cursor&complete=$complete"
        val bytes = try { get(url, 8L*1024*1024) } catch (e: IOException) {
            if (e.message == "HTTP 409") return@withContext null
            throw e
        }
        val doc = JSONObject(bytes.toString(Charsets.UTF_8))
        val revision = doc.getString("version")
        require(revision.matches(Regex("[0-9a-f]{32}")))
        val array = doc.getJSONArray("items")
        val start = doc.getInt("cursor")
        val data = buildList {
            for (i in 0 until array.length()) {
                val o = array.getJSONObject(i)
                val m = Media(o.getInt("id"),o.getString("name"),o.getString("folder"),o.getBoolean("video"),
                    o.getLong("bytes"),o.getInt("width"),o.getInt("height"),o.getLong("duration"),o.optString("codec"),catalog=revision)
                add(m)
            }
        }
        Page(revision,start,start+array.length(),doc.getBoolean("complete"),data)
    }
    suspend fun thumbnail(url: String, context: Context): Bitmap? = withContext(thumbJobs) {
        thumbs.get(url) ?: try {
            val bitmap = if (url.startsWith("content:")) {
                context.contentResolver.loadThumbnail(url.toUri(), android.util.Size(320,320), null)
            } else {
                val data = get(url, 2L*1024*1024)
                BitmapFactory.decodeByteArray(data,0,data.size)
            }
            bitmap?.also { thumbs.put(url,it) }
        } catch (e: CancellationException) { throw e }
          catch (_: Exception) { null }
    }
    suspend fun image(url: String, context: Context, edge: Int = 4096): Drawable = withContext(Dispatchers.IO) {
        val source = if (url.startsWith("content:"))
            ImageDecoder.createSource(context.contentResolver, url.toUri())
        else ImageDecoder.createSource(ByteBuffer.wrap(get(url, MAX_IMAGE_BYTES)))
        ImageDecoder.decodeDrawable(source) { decoder, info, _ ->
            val largest = maxOf(info.size.width, info.size.height)
            if (largest > edge) decoder.setTargetSampleSize((largest+edge-1)/edge)
        }
    }
}
