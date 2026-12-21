package br.local.midiaviewer

import android.content.Context
import android.content.res.Configuration
import android.os.Bundle
import java.util.Locale
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.grid.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.QueueMusic
import androidx.compose.material.icons.rounded.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.*
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.*
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.*
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import kotlinx.coroutines.*
import kotlinx.coroutines.flow.firstOrNull
import kotlinx.coroutines.channels.Channel

val Ink = Color(0xff09111c)
val Sea = Color(0xff83e6d3)
val Dim = Color(0xffb6cbdb)
val Slate = Color(0xff152432)

// Keep plural rules in the same language as the strings, even for unsupported system locales.
internal fun Context.withViewerLanguage(): Context {
    val config = resources.configuration
    val locales = config.locales
    val supported = setOf("pt", "en", "es")
    val preferred = (0 until locales.size()).map { locales[it] }
        .firstOrNull { it.language in supported } ?: Locale.forLanguageTag("pt-BR")
    if (locales[0] == preferred) return this
    return createConfigurationContext(Configuration(config).apply { setLocale(preferred) })
}

class MainActivity : ComponentActivity() {
    override fun attachBaseContext(newBase: Context) {
        super.attachBaseContext(newBase.withViewerLanguage())
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        setContent {
            MaterialTheme(colorScheme=darkColorScheme(primary=Sea, background=Ink, surface=Slate,
                onPrimary=Ink, onSurface=Color.White, onBackground=Color.White, surfaceContainerHigh=Slate)) {
                Surface(Modifier.fillMaxSize(), color=Ink) { App(this) }
            }
        }
    }
}

class Session {
    var version by mutableStateOf("")
    var all by mutableStateOf(listOf<Media>())
    var visible by mutableStateOf(listOf<Media>())
    var queue by mutableStateOf(listOf<Media>())
    val cycle = Cycle()
    var item by mutableStateOf<Media?>(null)
    var filter by mutableStateOf(Filter())
    var shuffle by mutableStateOf(false)
    var auto by mutableStateOf(false)
    var interval by mutableDoubleStateOf(3.0)
    var manualLoop by mutableStateOf(true)
    var autoLoop by mutableStateOf(false)
    var loop: Boolean
        get() = if (auto) autoLoop else manualLoop
        set(value) { if (auto) autoLoop = value else manualLoop = value }
    var speed by mutableDoubleStateOf(1.0)
    var volume by mutableFloatStateOf(1f)
    var brightness by mutableFloatStateOf(-1f)
    var panel by mutableStateOf("")
    var epoch by mutableIntStateOf(0)
    var receivedAll by mutableStateOf(false)
    private var pending by mutableIntStateOf(0)
    val complete get() = receivedAll && pending == 0
    private var waiting = false
    var cursor = 0
    var base = ""
    var resume by mutableDoubleStateOf(0.0)
    var paused by mutableStateOf(false)
    var message by mutableStateOf<Int?>(null)
    val captionJobs = mutableStateMapOf<Int,String>()
    fun url(m:Media, thumb:Boolean=false) = "$base/v1/"+(if(thumb)"thumb" else "media")+"/$version/${m.id}"
    fun accept(page: Page) {
        if (version != page.version) {
            captionJobs.clear()
            version = page.version
            all = emptyList(); visible = emptyList(); filter = Filter()
            cycle.reset(emptyList(),shuffle)
            queue = emptyList()
            panel = ""; open(null); message = null; pending = 0
        }
        cursor = page.next
        receivedAll = page.complete
        pending += page.items.size
        resumeWaiting()
    }
    fun append(items: List<Media>, checked: Int) {
        pending -= checked
        if (items.isNotEmpty()) {
            all = all + items
            val extra = items.filter(filter::accepts)
            visible = visible + extra
            cycle.add(extra, shuffle)
            queue = cycle.list
        }
        resumeWaiting()
    }
    fun resumeWaiting() {
        if (waiting && panel.isEmpty() && (complete || cycle.pos < queue.lastIndex)) move(1)
    }
    fun applyFilter(value:Filter) {
        panel = ""
        if (value == filter) return
        filter = value
        visible = all.filter(value::accepts)
        cycle.reset(visible,shuffle,item)
        queue = cycle.list
        if (item != null && cycle.current == null) open(visible.firstOrNull())
    }
    fun mix(again:Boolean=false) {
        shuffle = again || !shuffle
        cycle.reset(visible,shuffle,item)
        queue = cycle.list
        if (again && item != null && queue.size>1) move(1)
    }
    fun open(m:Media?, fromGallery:Boolean=false) {
        waiting=false
        if (message == R.string.looking_for_more_media) message=null
        item=m; panel=""; epoch++; resume=0.0; paused=false
        if (m!=null) {
            cycle.select(m, fromGallery, shuffle)
            queue=cycle.list
        }
    }
    fun move(step:Int) {
        if(step > 0 && cycle.pos == queue.lastIndex && !complete) {
            waiting=true
            message=R.string.looking_for_more_media
            return
        }
        open(cycle.move(step,shuffle))
        queue=cycle.list
    }
    fun incompatible(m:Media) {
        if (item != m) return
        val next = queue.getOrNull(cycle.pos+1)
        all=all-m; visible=visible-m
        cycle.reset(queue-m,false)
        queue=cycle.list
        open(next ?: queue.firstOrNull())
        message=R.string.unsupported_media_hidden
    }
}

@Composable
fun App(activity: MainActivity) {
    val s = remember { Session() }
    val compatibility = remember { Compatibility(activity.applicationContext) }
    var endpoint by remember { mutableStateOf<String?>(null) }
    var retry by remember { mutableIntStateOf(0) }
    var status by remember { mutableIntStateOf(R.string.looking_for_a_pc) }
    var connected by remember { mutableStateOf(false) }
    var searching by remember { mutableStateOf(true) }
    var stopping by remember { mutableStateOf(false) }
    var stopError by remember { mutableStateOf<Int?>(null) }
    val scope=rememberCoroutineScope()
    val grid = rememberLazyGridState()
    val prefs = remember { activity.getSharedPreferences("network",0) }
    var address by remember { mutableStateOf(prefs.getString("host","").orEmpty().takeUnless { it.contains("127.0.0.1") }.orEmpty()) }
    var inputError by remember { mutableStateOf(false) }
    fun disconnect() {
        s.open(null); s.version=""; s.cursor=0; s.receivedAll=false
        s.all=emptyList(); s.visible=emptyList(); s.queue=emptyList(); s.cycle.reset(emptyList(),false)
        connected=false
        Stream.clear()
    }
    fun stopSharing() {
        if (stopping || !connected) return
        val host=s.base
        val version=s.version
        stopping=true
        stopError=null
        scope.launch {
            try {
                val code=try { Stream.stopSharing(host,version) } catch (_:java.io.IOException) { null }
                if (code==204) {
                    searching=false
                    endpoint=null
                    disconnect()
                    status=R.string.sharing_stopped_on_the_pc
                } else {
                    stopError=when(code) {
                        404,405 -> R.string.update_midiaviewer_for_windows_to_version_1
                        409 -> R.string.the_pc_selection_changed_check_the_gallery
                        else -> R.string.the_pc_did_not_confirm_that_sharing
                    }
                }
            } finally { stopping=false }
        }
    }
    LaunchedEffect(endpoint,retry) {
        val host=endpoint ?: run {
            if(!searching) return@LaunchedEffect
            status=R.string.looking_for_a_pc
            val found=withTimeoutOrNull(7000) { discover(activity).firstOrNull() }
            if (found!=null) endpoint=found else status=R.string.no_pc_found
            return@LaunchedEffect
        }
        status=R.string.connecting_to_pc
        s.base=host
        var errors=0
        var checks:Job?=null
        var batches=Channel<Page>(Channel.UNLIMITED)
        while (isActive) {
            if (stopping) { delay(100); continue }
            try {
                val page=Stream.page(host,s.version,s.cursor,s.receivedAll) ?: continue
                ensureActive()
                if (host!=endpoint) return@LaunchedEffect
                if (stopping) continue
                if (page.version!=s.version) {
                    grid.requestScrollToItem(0)
                    checks?.cancel()
                    Stream.clear()
                    batches=Channel(Channel.UNLIMITED)
                    val incoming=batches
                    checks=launch {
                        for (batch in incoming) {
                            for (group in batch.items.chunked(24)) {
                                val compatible=withContext(Dispatchers.IO) {
                                    group.filter { m ->
                                        ensureActive()
                                        compatibility.supported(m) ?: compatibility.probe(
                                            "$host/v1/media/${batch.version}/${m.id}")
                                    }
                                }
                                if(s.version==batch.version) s.append(compatible,group.size)
                            }
                        }
                    }
                }
                s.accept(page)
                if(page.items.isNotEmpty()) batches.send(page)
                connected=true
                errors=0
            } catch (e: CancellationException) { throw e }
            catch (_: Exception) {
                ensureActive()
                if (host!=endpoint) return@LaunchedEffect
                if (stopping) continue
                if (connected && errors++ < 1) { delay(350); continue }
                checks?.cancel()
                disconnect()
                status=R.string.pc_unavailable
                return@LaunchedEffect
            }
        }
    }
    val playing=s.item!=null
    LaunchedEffect(s.panel) { s.resumeWaiting() }
    LaunchedEffect(playing) {
        val control = WindowCompat.getInsetsController(activity.window,activity.window.decorView)
        control.systemBarsBehavior=WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
        if (playing) control.hide(WindowInsetsCompat.Type.systemBars()) else control.show(WindowInsetsCompat.Type.systemBars())
    }
    BackHandler(playing || s.panel!="") {
        if(s.panel!="") s.panel="" else s.open(null)
    }
    Box(Modifier.fillMaxSize()) {
        if (!connected) Connect(stringResource(status),address,inputError,{ address=it;inputError=false },{
            val host=br.local.midiaviewer.endpoint(address)
            inputError=host==null
            if(host!=null) {
                if(!host.contains("127.0.0.1")) prefs.edit().putString("host",address).apply()
                endpoint=host;retry++
            }
        },{searching=true;endpoint=null;retry++})
        else {
            s.item?.let { m ->
                key(s.version,s.epoch) { Viewer(s,m,activity) }
            } ?: Gallery(s,grid,stop={
                stopError=null
                s.panel="stop"
            }) {
                searching=false;disconnect();endpoint=null;retry++
                status=R.string.choose_another_pc
            }
            when(s.panel) {
                "filter" -> Filters(s) { grid.requestScrollToItem(0) }
                "queue" -> Playlist(s)
                "slides" -> Slideshow(s)
            }
            if (s.panel=="stop" || stopping) {
                AlertDialog(
                    onDismissRequest={if (!stopping) s.panel=""},
                    icon={Icon(Icons.Rounded.WifiOff,null)},
                    title={Text(stringResource(R.string.stop_sharing_on_the_pc))},
                    text={
                        Column(verticalArrangement=Arrangement.spacedBy(12.dp)) {
                            Text(stringResource(R.string.all_devices_will_disconnect_from_to_share,s.base.removePrefix("http://")))
                            stopError?.let { Text(stringResource(it),color=MaterialTheme.colorScheme.error) }
                        }
                    },
                    confirmButton={
                        TextButton(onClick=::stopSharing,enabled=!stopping) {
                            Text(if(stopping) stringResource(R.string.stopping) else stringResource(R.string.stop_on_pc))
                        }
                    },
                    dismissButton={TextButton({s.panel=""},enabled=!stopping) { Text(stringResource(R.string.cancel)) }}
                )
            }
        }
        s.message?.let { message ->
            LaunchedEffect(s.message) { delay(2600);s.message=null }
            Text(stringResource(message),Modifier.align(Alignment.BottomCenter).navigationBarsPadding().padding(24.dp)
                .background(Slate,RoundedCornerShape(16.dp)).padding(14.dp),color=Sea)
        }
    }
}

@Composable
fun Action(label:String, icon: ImageVector, active:Boolean=false, click:()->Unit) {
    IconButton(onClick=click) { Icon(icon,label,tint=if(active) Sea else Color.White) }
}

@Composable
fun Connect(status:String,address:String,error:Boolean,edit:(String)->Unit,connect:()->Unit,search:()->Unit) {
    Box(Modifier.fillMaxSize().safeDrawingPadding().imePadding().verticalScroll(rememberScrollState()),contentAlignment=Alignment.Center) {
        Column(Modifier.widthIn(max=460.dp).padding(26.dp),verticalArrangement=Arrangement.spacedBy(16.dp)) {
            Image(painterResource(R.drawable.midia),null,Modifier.size(70.dp))
            Text("MidiaViewer",fontSize=32.sp,fontWeight=FontWeight.Bold)
            Text(status,color=Sea,fontSize=18.sp)
            Text(stringResource(R.string.on_the_pc_open_a_folder_and),color=Dim)
            Button(onClick=search,modifier=Modifier.fillMaxWidth()) {
                Icon(Icons.Rounded.Wifi,null); Spacer(Modifier.width(10.dp));Text(stringResource(R.string.search_again))
            }
            HorizontalDivider()
            Text(stringResource(R.string.manual_connection),fontWeight=FontWeight.Bold)
            OutlinedTextField(address, edit, singleLine=true, label={Text(stringResource(R.string.address_shown_on_pc))},
                placeholder={Text("192.168.1.20:48765")}, isError=error, modifier=Modifier.fillMaxWidth())
            if(error) Text(stringResource(R.string.enter_the_local_ip_address_and_port),color=MaterialTheme.colorScheme.error)
            OutlinedButton(connect,Modifier.fillMaxWidth(),enabled=address.isNotBlank()){ Text(stringResource(R.string.connect)) }
        }
    }
}

@Composable
fun Gallery(s:Session,grid:LazyGridState,stop:()->Unit,disconnect:()->Unit) {
    Column(Modifier.fillMaxSize().safeDrawingPadding()) {
        Row(Modifier.fillMaxWidth().padding(start=16.dp,end=4.dp),verticalAlignment=Alignment.CenterVertically) {
            Column(Modifier.weight(1f).padding(vertical=10.dp)) {
                Text("MidiaViewer",fontWeight=FontWeight.Bold,fontSize=20.sp,maxLines=1,overflow=TextOverflow.Ellipsis)
                val count = s.visible.size
                Text("●  Wi-Fi  ·  "+pluralStringResource(R.plurals.item_count,count,count),fontSize=12.sp,color=Sea)
            }
            Action(stringResource(R.string.filters),Icons.Rounded.Tune,s.filter!=Filter()){s.panel="filter"}
            Action(stringResource(R.string.shuffle),Icons.Rounded.Shuffle,s.shuffle){s.mix()}
            Action(stringResource(R.string.playlist),Icons.AutoMirrored.Rounded.QueueMusic){s.panel="queue"}
            Action(stringResource(R.string.stop_pc_sharing),Icons.Rounded.WifiOff,click=stop)
        }
        if(!s.complete) LinearProgressIndicator(Modifier.fillMaxWidth())
        Row(Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()).padding(horizontal=10.dp),
            horizontalArrangement=Arrangement.spacedBy(6.dp)) {
            FilterKind.entries.forEach { type ->
                FilterChip(s.filter.kind==type,{s.applyFilter(s.filter.copy(kind=type));grid.requestScrollToItem(0)},{Text(stringResource(type.label))})
            }
            AssistChip({s.panel="slides"},{Text(stringResource(R.string.slideshow))},leadingIcon={Icon(Icons.Rounded.Slideshow,null)})
            if(s.filter!=Filter()) AssistChip({s.applyFilter(Filter())},{Text(stringResource(R.string.clear_filters))})
            AssistChip(disconnect,{Text(stringResource(R.string.switch_pc))})
        }
        if (s.visible.isEmpty()) Box(Modifier.fillMaxSize(),contentAlignment=Alignment.Center) {
            Text(when { !s.complete -> stringResource(R.string.loading_library);s.all.isEmpty() -> stringResource(R.string.no_supported_media);else -> stringResource(R.string.no_results) },color=Dim)
        }
        LazyVerticalGrid(GridCells.Adaptive(116.dp),state=grid,contentPadding=PaddingValues(6.dp),
            horizontalArrangement=Arrangement.spacedBy(4.dp),verticalArrangement=Arrangement.spacedBy(4.dp)) {
            items(s.visible,key={s.version + ":" + it.id}) { m ->
                val url=s.url(m,true)
                val bitmap by produceState<android.graphics.Bitmap?>(null,url){ value=Stream.thumbnail(url) }
                Box(Modifier.aspectRatio(1f).clip(RoundedCornerShape(9.dp)).background(Slate).clickable{s.open(m,true)}) {
                    if(bitmap!=null) Image(bitmap!!.asImageBitmap(),m.name,Modifier.fillMaxSize(),contentScale=ContentScale.Crop)
                    else Icon(if(m.video)Icons.Rounded.Movie else Icons.Rounded.Photo,m.name,Modifier.align(Alignment.Center), tint=Dim)
                    if(m.video || m.ext=="gif") Text(if(m.video)"▶ "+clock(m.duration/1000.0) else "GIF",
                        Modifier.align(Alignment.BottomEnd).padding(5.dp).background(Color.Black.copy(.7f),RoundedCornerShape(5.dp))
                            .padding(horizontal=5.dp,vertical=2.dp),fontSize=11.sp)
                }
            }
        }
    }
}
