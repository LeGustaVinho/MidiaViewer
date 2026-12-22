package br.local.midiaviewer

import android.content.Context
import android.graphics.BitmapFactory
import android.media.MediaMetadataRetriever
import android.net.Uri
import android.provider.DocumentsContract
import android.provider.DocumentsContract.Document
import kotlinx.coroutines.*
import kotlinx.coroutines.flow.flow
import kotlinx.coroutines.flow.flowOn

// Only descend into the tree granted by the system picker. No storage-wide permission.
internal fun localFolder(context: Context, tree: Uri) = flow {
    val resolver = context.contentResolver
    val columns = arrayOf(Document.COLUMN_DOCUMENT_ID, Document.COLUMN_DISPLAY_NAME,
        Document.COLUMN_MIME_TYPE, Document.COLUMN_SIZE)
    val folders = ArrayDeque<Pair<String,String>>()
    folders.add(DocumentsContract.getTreeDocumentId(tree) to "")
    val seen = mutableSetOf<String>()
    val batch = mutableListOf<Media>()
    var id = -1
    while (folders.isNotEmpty()) {
        val (parent, folder) = folders.removeFirst()
        val children = DocumentsContract.buildChildDocumentsUriUsingTree(tree, parent)
        val cursor = try { resolver.query(children, columns, null, null, null) }
                     catch (e: Exception) { if (folder.isEmpty()) throw e else null }
        cursor?.use {
            while (it.moveToNext()) {
                currentCoroutineContext().ensureActive()
                val doc = it.getString(0) ?: continue
                if (!seen.add(doc)) continue
                val name = it.getString(1) ?: continue
                val mime = it.getString(2) ?: continue
                if (mime == Document.MIME_TYPE_DIR) {
                    folders.add(doc to "$folder/$name")
                    continue
                }
                val video = mime.startsWith("video/")
                if (!video && !mime.startsWith("image/")) continue
                val size = it.getLong(3)
                if (!video && size > MAX_IMAGE_BYTES) continue
                val uri = DocumentsContract.buildDocumentUriUsingTree(tree, doc)
                var w = 0
                var h = 0
                var duration = 0L
                try {
                    if (video) {
                        val info = MediaMetadataRetriever()
                        try {
                            info.setDataSource(context,uri)
                            w = info.extractMetadata(MediaMetadataRetriever.METADATA_KEY_VIDEO_WIDTH)?.toIntOrNull() ?: 0
                            h = info.extractMetadata(MediaMetadataRetriever.METADATA_KEY_VIDEO_HEIGHT)?.toIntOrNull() ?: 0
                            duration = info.extractMetadata(MediaMetadataRetriever.METADATA_KEY_DURATION)?.toLongOrNull() ?: 0
                            if (info.extractMetadata(MediaMetadataRetriever.METADATA_KEY_VIDEO_ROTATION) in listOf("90","270")) {
                                val tmp = h
                                h = w
                                w = tmp
                            }
                        } finally { info.release() }
                    } else {
                        val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }
                        resolver.openInputStream(uri)?.use { input -> BitmapFactory.decodeStream(input,null,bounds) }
                        if (bounds.outWidth <= 0) continue
                        w = bounds.outWidth
                        h = bounds.outHeight
                    }
                } catch (e: CancellationException) { throw e }
                  catch (_: Exception) { if (!video) continue } // mpv can read additional containers.
                batch.add(Media(id--,name,folder.trimStart('/'),video,size,w,h,duration,"",uri.toString()))
                if (batch.size >= 24 || id == -2) {
                    emit(batch.toList())
                    batch.clear()
                }
            }
        }
    }
    if (batch.isNotEmpty()) emit(batch.toList())
}.flowOn(Dispatchers.IO)
