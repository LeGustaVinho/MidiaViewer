package br.local.midiaviewer

import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.selection.selectable
import androidx.compose.ui.semantics.Role
import androidx.compose.foundation.lazy.*
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.*
import androidx.compose.ui.graphics.Color
import kotlinx.coroutines.launch
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.*
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties

@Composable
fun Sheet(s:Session, title:String, content:@Composable ColumnScope.()->Unit) {
    Dialog({s.panel=""}, DialogProperties(usePlatformDefaultWidth=false)) {
        Surface(Modifier.fillMaxSize(),color=Ink) {
            Column(Modifier.safeDrawingPadding().imePadding().widthIn(max=620.dp).padding(horizontal=16.dp)) {
                Row(verticalAlignment=Alignment.CenterVertically) {
                    Text(title,Modifier.weight(1f),fontWeight=FontWeight.Bold,fontSize=22.sp)
                    Action(stringResource(R.string.close),Icons.Rounded.Close){s.panel=""}
                }
                content()
            }
        }
    }
}

@Composable
fun Choice(options:List<String>,value:String,change:(String)->Unit) {
    Row(Modifier.horizontalScroll(rememberScrollState()),horizontalArrangement=Arrangement.spacedBy(6.dp)) {
        options.forEach { v->FilterChip(v==value,{change(v)},{Text(v)}) }
    }
}

@Composable
fun EntryField(text:String,label:String,modifier:Modifier=Modifier,numeric:Boolean=false,onEdit:(String)->Unit) {
    OutlinedTextField(text,onEdit,modifier.padding(vertical=4.dp),singleLine=true,label={Text(label,maxLines=1)},
        keyboardOptions=KeyboardOptions(keyboardType=if(numeric)KeyboardType.Decimal else KeyboardType.Text))
}

@Composable
fun Filters(s:Session,resetScroll:()->Unit) {
    var draft by remember { mutableStateOf(s.filter) }
    Sheet(s,stringResource(R.string.filter_media)) {
        Column(Modifier.weight(1f).verticalScroll(rememberScrollState())) {
            EntryField(draft.query,stringResource(R.string.file_name),Modifier.fillMaxWidth()){draft=draft.copy(query=it)}
            Row(Modifier.horizontalScroll(rememberScrollState()),horizontalArrangement=Arrangement.spacedBy(6.dp)) {
                FilterKind.entries.forEach { kind ->
                    FilterChip(draft.kind==kind,{draft=draft.copy(kind=kind)},{Text(stringResource(kind.label))})
                }
            }
            Text(stringResource(R.string.orientation),color=Dim)
            Row(Modifier.horizontalScroll(rememberScrollState()),horizontalArrangement=Arrangement.spacedBy(6.dp)) {
                ShapeFilter.entries.forEach { shape ->
                    FilterChip(draft.orientation==shape,{draft=draft.copy(orientation=shape)},{Text(stringResource(shape.label))})
                }
            }
            EntryField(draft.ext,stringResource(R.string.extensions_e_g_jpg_mp4),Modifier.fillMaxWidth()){draft=draft.copy(ext=it)}
            EntryField(draft.include,stringResource(R.string.include_subfolders),Modifier.fillMaxWidth()){draft=draft.copy(include=it)}
            EntryField(draft.exclude,stringResource(R.string.exclude_subfolders),Modifier.fillMaxWidth()){draft=draft.copy(exclude=it)}
            listOf(stringResource(R.string.size_mb),stringResource(R.string.width_px),stringResource(R.string.height_px),stringResource(R.string.duration_s)).forEachIndexed { i,label ->
                if(i!=3 || draft.kind==FilterKind.VIDEOS) {
                    Text(label,color=Dim,modifier=Modifier.padding(top=8.dp))
                    Row(horizontalArrangement=Arrangement.spacedBy(8.dp)){
                        listOf(stringResource(R.string.minimum),stringResource(R.string.maximum)).forEachIndexed { j,key ->
                            val k=i*2+j
                            EntryField(draft.limits[k],key,Modifier.weight(1f),true){v->
                                draft=draft.copy(limits=draft.limits.toMutableList().also{it[k]=v})
                            }
                        }
                    }
                }
            }
            if(!draft.valid()) Text(stringResource(R.string.check_the_ranges_and_numbers),color=MaterialTheme.colorScheme.error)
        }
        Row(Modifier.fillMaxWidth().padding(vertical=8.dp), horizontalArrangement=Arrangement.SpaceBetween){
            TextButton({draft=Filter()}) { Text(stringResource(R.string.clear)) }
            Button({s.applyFilter(draft);resetScroll()},enabled=draft.valid()){
                Text(stringResource(R.string.apply,s.all.count(draft::accepts)))
            }
        }
    }
}

@Composable
fun Playlist(s:Session) {
    Sheet(s,stringResource(R.string.playlist)) {
        val state=rememberLazyListState(s.cycle.pos.coerceAtLeast(0))
        val scope=rememberCoroutineScope()
        Row(Modifier.horizontalScroll(rememberScrollState()),verticalAlignment=Alignment.CenterVertically) {
            FilterChip(s.shuffle,{s.mix()},{Text(stringResource(R.string.shuffle_mode))})
            if(s.shuffle) TextButton({s.mix(true)}) {Text(stringResource(R.string.reshuffle))}
            if(s.cycle.pos>=0) TextButton({scope.launch { state.scrollToItem(s.cycle.pos.coerceAtLeast(0)) }}) { Text(stringResource(R.string.go_to_current)) }
        }
        LazyColumn(state=state) {
            itemsIndexed(s.queue,key={_,m->m.key}) { index,m->
                val selected = m==s.cycle.current
                Row(Modifier.fillMaxWidth().background(if(selected) Slate else Color.Transparent)
                    .clickable {s.open(m)}.padding(vertical=14.dp),verticalAlignment=Alignment.CenterVertically){
                    Text((index+1).toString(),Modifier.width(44.dp),color=if(selected) Sea else Dim)
                    Column(Modifier.weight(1f)){
                        Text(m.name,color=if(selected) Sea else Color.White,maxLines=1,overflow=TextOverflow.Ellipsis)
                        Text((if(m.localUri!=null) stringResource(R.string.phone) else "PC")+"  ·  "+stringResource(m.kindLabel)+"  ·  "+m.width+" × "+m.height,color=Dim,fontSize=12.sp)
                    }
                    if(m.video) Text(clock(m.duration/1000.0),color=Dim)
                }
            }
        }
    }
}

@Composable
fun VideoEndChoices(selected:VideoEnd, select:(VideoEnd)->Unit) {
    Text(stringResource(R.string.end_title), color=Sea, modifier=Modifier.padding(top=8.dp))
    VideoEnd.entries.forEach { mode ->
        Row(Modifier.fillMaxWidth().heightIn(min=48.dp)
            .selectable(selected==mode,role=Role.RadioButton,onClick={select(mode)}),
            verticalAlignment=Alignment.CenterVertically) {
            RadioButton(selected==mode,null)
            Text(stringResource(mode.label),Modifier.padding(start=12.dp))
        }
    }
}

@Composable
fun Slideshow(s:Session) {
    var end by remember { mutableStateOf(s.slideshowEnd) }
    var seconds by remember { mutableStateOf(java.text.DecimalFormat("0.########").format(s.interval)) }
    val duration=seconds.replace(',','.').toDoubleOrNull()?.takeIf { it in 0.1..86400.0 }
    AlertDialog(onDismissRequest={s.panel=""},title={Text(stringResource(R.string.slideshow))},text={
        Column(Modifier.verticalScroll(rememberScrollState())) {
            EntryField(seconds,stringResource(R.string.seconds_per_photo),Modifier.fillMaxWidth(),true){seconds=it}
            if(duration==null) Text(stringResource(R.string.from_0_1_to_86_400_seconds_label),color=MaterialTheme.colorScheme.error)
            VideoEndChoices(end){end=it}
        }
    },confirmButton={
        TextButton({
            s.interval=duration ?: return@TextButton
            s.slideshowEnd=end
            s.auto=true;s.panel=""
            if(s.item==null) s.open(s.cycle.current ?: s.queue.firstOrNull())
        },enabled=duration!=null && s.queue.isNotEmpty()){Text(if(s.auto && s.item!=null)stringResource(R.string.save) else stringResource(R.string.start))}
    },dismissButton={
        TextButton({s.auto=false;s.panel=""}){Text(if(s.auto)stringResource(R.string.turn_off) else stringResource(R.string.cancel))}
    })
}
