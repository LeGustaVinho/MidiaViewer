package br.local.midiaviewer

import androidx.core.net.toUri
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.*
import org.json.JSONObject
import java.util.Locale

private data class Source(val key:String,val kind:String,val name:String)

private fun JSONObject.codes(key:String):List<String> {
    val values=getJSONArray(key)
    return List(values.length()){values.getString(it)}
}

private fun stageLabel(stage:String)=when(stage) {
    "queued" -> R.string.cap_queued
    "checking" -> R.string.cap_checking
    "speech_download" -> R.string.cap_speech_download
    "large_download" -> R.string.cap_large_download
    "review_download" -> R.string.cap_review_download
    "deepseek_download" -> R.string.cap_deepseek_download
    "context" -> R.string.cap_context
    "semantic" -> R.string.cap_semantic
    "retry_cpu" -> R.string.cap_retry_cpu
    "translation_download" -> R.string.cap_translation_download
    "speech" -> R.string.cap_speech
    "extract" -> R.string.cap_extract
    "translate" -> R.string.cap_translate
    "speech_review" -> R.string.cap_speech_review
    "translation_review" -> R.string.cap_translation_review
    "done" -> R.string.cap_done
    "cancelled" -> R.string.cap_cancelled
    "error_empty" -> R.string.cap_error_empty
    "error_source" -> R.string.cap_error_source
    "error_download" -> R.string.cap_error_download
    "error_speech" -> R.string.cap_error_speech
    "error_translation" -> R.string.cap_error_translation
    "error_cpu" -> R.string.cap_error_cpu
    "error_save" -> R.string.cap_error_save
    "error_server" -> R.string.cap_error_server
    else -> R.string.cap_error_server
}

@Composable
private fun Language(title:String, special:String, codes:List<String>, value:String, choose:(String)->Unit) {
    val locale=androidx.compose.ui.platform.LocalConfiguration.current.locales[0]
    val names=remember(codes,locale) {
        codes.associateWith { code ->
            val name=Locale.forLanguageTag(code.replace('_','-')).getDisplayName(locale)
            if(name.isBlank() || name==code) code else "$name ($code)"
        }
    }
    var open by remember { mutableStateOf(false) }
    Text(title,color=Dim)
    OutlinedButton({open=true},Modifier.fillMaxWidth()) { Text(names[value] ?: special) }
    if(open) {
        var filter by remember { mutableStateOf("") }
        AlertDialog(onDismissRequest={open=false}, title={ Text(title) }, confirmButton={},
            dismissButton={TextButton({open=false}){ Text(stringResource(R.string.cancel)) }},
            text={
                Column {
                    OutlinedTextField(filter,{filter=it},singleLine=true,label={Text(stringResource(R.string.cap_search))})
                    val found=remember(names,filter) {
                        names.entries.filter{it.value.contains(filter.trim(),ignoreCase=true)}.sortedBy{it.value}
                    }
                    LazyColumn(Modifier.heightIn(max=360.dp)) {
                        item {Text(special,Modifier.fillMaxWidth().clickable{choose("");open=false}.padding(vertical=14.dp),color=Sea)}
                        items(found,key={it.key}) { option ->
                            Text(option.value,Modifier.fillMaxWidth().clickable{choose(option.key);open=false}.padding(vertical=14.dp))
                        }
                    }
                }
            })
    }
}

@Composable
fun Captions(s:Session,m:Media,v:Video) {
    val root="${s.base}/v1/subtitles/${s.version}/${m.id}"
    val scope=rememberCoroutineScope()
    val showing=s.panel=="captions"
    val job=s.captionJobs[m.id]
    var sources by remember { mutableStateOf<List<Source>>(emptyList()) }
    var speech by remember { mutableStateOf<List<String>>(emptyList()) }
    var targets by remember { mutableStateOf<List<String>>(emptyList()) }
    var source by remember { mutableStateOf<Source?>(null) }
    var from by remember { mutableStateOf("") }
    var to by remember { mutableStateOf("") }
    var high by remember { mutableStateOf(true) }
    var qualityAvailable by remember { mutableStateOf(false) }
    var supportsDeepSeek by remember { mutableStateOf(false) }
    var deepSeek by remember { mutableStateOf(false) }
    var busy by remember { mutableStateOf(false) }
    var message by remember { mutableIntStateOf(0) }
    var percent by remember { mutableIntStateOf(-1) }
    var result by remember { mutableStateOf("") }
    LaunchedEffect(showing) {
        if(!showing || job!=null || busy)return@LaunchedEffect
        busy=true
        message=R.string.cap_loading
        try {
            val data=Stream.caption("$root/sources")
            val list=data.getJSONArray("sources")
            sources=List(list.length()) {
                val o=list.getJSONObject(it)
                Source(o.getString("key"),o.getString("kind"),o.getString("name"))
            }
            speech=data.codes("speech")
            targets=data.codes("targets")
            qualityAvailable=data.has("quality") && data.codes("quality").containsAll(listOf("high","fast"))
            supportsDeepSeek=data.has("reviewers") && "deepseek" in data.codes("reviewers")
            if (!supportsDeepSeek) deepSeek=false
            if(source !in sources) {source=sources.firstOrNull();from=""}
            message=if(sources.isEmpty()) R.string.cap_none else 0
        } catch(e:CancellationException){throw e}
        catch(_:Exception){message=R.string.cap_error_server}
        finally {busy=false}
    }
    // Keep following the PC while the sheet is hidden. Only this video's player can receive the result.
    LaunchedEffect(job) {
        if(job==null)return@LaunchedEffect
        try {
            var failures=0
            while(isActive) {
                val status=try { Stream.caption("$root/$job/status") }
                    catch(e:java.io.IOException) {
                        if(++failures>=4)throw e
                        delay(1000); continue
                    }
                failures=0
                val stage=status.getString("stage")
                message=stageLabel(stage)
                percent=status.optInt("percent",-1)
                if(status.getBoolean("finished")) {
                    if(stage=="done") {
                        result=status.getString("name")
                        v.loadCaption("$root/$job/caption.srt",result)
                    }
                    break
                }
                delay(650)
            }
        } catch(e:CancellationException){throw e}
        catch(_:Exception){message=R.string.cap_error_server}
        if(s.panel!="captions") s.message=message
        percent=-1
        s.captionJobs.remove(m.id)
    }
    if(!showing)return
    Sheet(s,stringResource(R.string.cap_create)) {
        Column(Modifier.fillMaxWidth().verticalScroll(rememberScrollState()),verticalArrangement=Arrangement.spacedBy(10.dp)) {
            Text(m.name,color=Sea)
            if(!busy && job==null && sources.isNotEmpty()) {
                Text(stringResource(R.string.cap_source),color=Dim)
                sources.forEach { item ->
                    val kind=when(item.kind) {
                        "audio" -> stringResource(R.string.audio)
                        "srt" -> "SRT"
                        else -> stringResource(R.string.subtitles)
                    }
                    Row(Modifier.fillMaxWidth().clickable { source=item;from="" },
                        verticalAlignment=androidx.compose.ui.Alignment.CenterVertically) {
                        RadioButton(source==item,null,Modifier.padding(10.dp))
                        Text("$kind · ${item.name}")
                    }
                }
                val audio=source?.kind=="audio"
                Language(stringResource(R.string.cap_from),stringResource(R.string.cap_auto),
                    if(audio)speech else targets,from){from=it}
                if(!audio) Text(stringResource(R.string.cap_detect_text),color=Dim)
                Language(stringResource(R.string.cap_to),stringResource(R.string.cap_original),targets,to){to=it}
                if (qualityAvailable && (audio || (to.isNotEmpty() && to != from))) {
                    Text(stringResource(R.string.cap_quality), color=Dim)
                    Row(horizontalArrangement=Arrangement.spacedBy(10.dp)) {
                        for (option in listOf(true, false)) {
                            FilterChip(selected=high==option, onClick={high=option},
                                label={Text(stringResource(if(option) R.string.cap_high else R.string.cap_fast))})
                        }
                    }
                    if(high && supportsDeepSeek) {
                        Text(stringResource(R.string.cap_reviewer), color=Dim)
                        Row(horizontalArrangement=Arrangement.spacedBy(10.dp)) {
                            FilterChip(selected=!deepSeek, onClick={deepSeek=false}, label={Text("Qwen3")})
                            FilterChip(selected=deepSeek, onClick={deepSeek=true}, label={Text("DeepSeek R1")})
                        }
                    }
                    Text(stringResource(when {
                        !high -> R.string.cap_fast_info
                        deepSeek -> R.string.cap_deepseek_info
                        else -> R.string.cap_high_info
                    }),color=Sea)
                }
            }
            Text(stringResource(R.string.cap_local),color=Dim)
            if(message!=0) Text(stringResource(message)+(if(percent>=0)"  $percent%" else ""),color=Sea)
            if(result.isNotEmpty()) Text(result)
            if(busy || job!=null) {
                if(percent<0) LinearProgressIndicator(Modifier.fillMaxWidth())
                else LinearProgressIndicator(progress={percent/100f},modifier=Modifier.fillMaxWidth())
                if(job!=null) OutlinedButton({
                    scope.launch {
                        try {Stream.caption("$root/$job/cancel",true)}
                        catch(_:java.io.IOException){message=R.string.cap_error_server}
                    }
                }) {Text(stringResource(R.string.cancel))}
            } else if(source!=null) {
                Button({
                    val query="$root/start".toUri().buildUpon()
                        .appendQueryParameter("source",source!!.key)
                        .appendQueryParameter("from",from.ifEmpty{"auto"})
                        .appendQueryParameter("to",to.ifEmpty{"original"})
                        .apply {
                            if(qualityAvailable) appendQueryParameter("quality", if(high) "high" else "fast")
                            if(high && supportsDeepSeek && deepSeek) appendQueryParameter("reviewer","deepseek")
                        }.build()
                    busy=true
                    result=""
                    message=R.string.cap_queued
                    scope.launch {
                        try {
                            val key=Stream.caption(query.toString(),true).getString("job")
                            require(key.matches(Regex("[0-9a-f]{32}")))
                            s.captionJobs[m.id]=key
                        } catch(e:CancellationException){throw e}
                        catch(e:Exception){message=if(e.message=="HTTP 429") R.string.cap_busy else R.string.cap_error_server}
                        finally {busy=false}
                    }
                },Modifier.fillMaxWidth()){Text(stringResource(if(source?.kind=="srt" && to.isEmpty()) R.string.cap_load else R.string.cap_begin))}
            }
            Spacer(Modifier.height(20.dp))
        }
    }
}
