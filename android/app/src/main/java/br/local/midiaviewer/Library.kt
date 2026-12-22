package br.local.midiaviewer

import kotlin.random.Random

enum class FilterKind(val label:Int) { ALL(R.string.label_all), PHOTOS(R.string.photos), VIDEOS(R.string.videos) }
enum class ShapeFilter(val label:Int) { ANY(R.string.label_any), LANDSCAPE(R.string.landscape), PORTRAIT(R.string.portrait), SQUARE(R.string.square) }

data class Media(
    val id: Int, val name: String, val folder: String, val video: Boolean,
    val bytes: Long, val width: Int, val height: Int, val duration: Long, val codec: String,
    val localUri: String? = null, val catalog: String = ""
) {
    val key get() = localUri ?: "pc:$catalog:$id"
    val ext get() = name.substringAfterLast('.', "").lowercase()
    val kindLabel get() = if (video) R.string.video_label else if (ext == "gif") R.string.gif else R.string.photo
    val orientation get() = when {
        width > height -> ShapeFilter.LANDSCAPE
        width < height -> ShapeFilter.PORTRAIT
        else -> ShapeFilter.SQUARE
    }
}

fun clock(seconds: Double): String {
    val s = seconds.toInt().coerceAtLeast(0)
    return if (s >= 3600) "%d:%02d:%02d".format(s/3600, s/60%60, s%60)
    else "%d:%02d".format(s/60, s%60)
}

data class Filter(
    val query: String = "", val kind: FilterKind = FilterKind.ALL, val orientation: ShapeFilter = ShapeFilter.ANY,
    val ext: String = "", val include: String = "", val exclude: String = "",
    val limits: List<String> = List(8) { "" }
) {
    private fun terms(s: String) = s.replace('\\','/').split(',', ';').map { it.trim().trim('/') }.filter { it.isNotEmpty() }
    private val extensions = terms(ext).map { it.trimStart('.') }
    private val folders = terms(include)
    private val excluded = terms(exclude)
    private val nums = limits.map { it.replace(',', '.').toDoubleOrNull() }
    fun valid() = (0 until (if(kind == FilterKind.VIDEOS) 8 else 6)).all { i ->
        (limits[i].isBlank() || nums[i]?.let { it.isFinite() && it >= 0 } == true) &&
            (i%2 != 0 || (nums[i] ?: 0.0) <= (nums[i+1] ?: Double.MAX_VALUE))
    }
    fun accepts(m: Media): Boolean {
        fun matches(term: String) = ("/"+m.folder+"/").contains("/"+term+"/", true)
        fun inRange(i: Int, n: Double) = n >= (nums[i] ?: 0.0) && n <= (nums[i+1] ?: Double.MAX_VALUE)
        return m.name.contains(query.trim(), true) &&
            (kind == FilterKind.ALL || (kind == FilterKind.VIDEOS) == m.video) &&
            (orientation == ShapeFilter.ANY || orientation == m.orientation) &&
            (extensions.isEmpty() || extensions.any { it.equals(m.ext, true) }) &&
            (folders.isEmpty() || folders.any(::matches)) && excluded.none(::matches) &&
            inRange(0, m.bytes / 1048576.0) && inRange(2, m.width.toDouble()) &&
            inRange(4, m.height.toDouble()) && (kind != FilterKind.VIDEOS || (nums[6]==null && nums[7]==null) ||
                (m.duration > 0 && inRange(6, m.duration / 1000.0)))
    }
}

// Keep the gallery in catalog order. Only the unplayed suffix can change as new pages arrive.
class Cycle(private val random: Random = Random.Default) {
    var list = listOf<Media>()
        private set
    var pos = -1
        private set
    private var previous = listOf<Media>()
    private var following = listOf<Media>()
    val current get() = list.getOrNull(pos)
    fun reset(items: List<Media>, shuffle: Boolean, keep: Media? = null) {
        previous = emptyList()
        following = emptyList()
        list = if (!shuffle) items else items.shuffled(random).let {
            if (keep != null && keep in it) listOf(keep) + (it - keep) else it
        }
        pos = if (keep == null) -1 else list.indexOf(keep)
    }
    // Remove only the unavailable source. Preserve the order and cursor of the other one.
    fun retain(keep: (Media) -> Boolean) {
        previous = emptyList()
        following = emptyList()
        pos = list.take(pos + 1).count(keep) - 1
        list = list.filter(keep)
    }
    fun add(items: List<Media>, shuffle: Boolean) {
        if (items.isEmpty()) return
        list = if (!shuffle) list + items else list.take(pos+1) + (list.drop(pos+1)+items).shuffled(random)
        following = emptyList()
    }
    fun select(m: Media, fromGallery: Boolean = false, shuffle: Boolean = false) {
        val at = list.indexOf(m)
        if (fromGallery && shuffle && at > pos + 1) {
            list = list.toMutableList().apply { add(pos + 1, removeAt(at)) }
            pos++
        } else pos = at
    }
    fun move(step: Int, shuffle: Boolean): Media? {
        if (list.isEmpty()) return null
        val next = pos + step
        when {
            next >= list.size -> {
                val last = current
                previous = list
                list = following.ifEmpty {
                    if (!shuffle) list else list.shuffled(random).toMutableList().apply {
                        if (size > 1 && first() == last) java.util.Collections.swap(this, 0, 1)
                    }
                }
                following = emptyList()
                pos = 0
            }
            next < 0 -> {
                if (previous.isNotEmpty()) {
                    following = list
                    list = previous
                    previous = emptyList()
                }
                pos = list.lastIndex
            }
            else -> pos = next
        }
        return current
    }
}
