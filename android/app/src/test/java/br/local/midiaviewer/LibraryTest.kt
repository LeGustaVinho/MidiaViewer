package br.local.midiaviewer

import kotlin.random.Random
import org.junit.Assert.*
import org.junit.Test

class LibraryTest {
    private fun clip(id:Int) = Media(id,"Clipe $id.MP4","2025/Férias",true,1048576,720,1280,35000,"AVC")

    @Test fun mixedPlaylistSurvivesDisconnectAndNewCatalog() {
        val s=Session()
        s.hasFolder=true
        val local=(1..4).map { clip(it).copy(localUri="content://folder/$it") }
        s.append(local,0)
        s.mix()
        s.open(s.queue.first())
        s.controls.value=false
        s.move(1)
        assertFalse(s.controls.value)
        val current=s.item
        val epoch=s.epoch
        val filtered=s.queue.take(2)
        val pc=clip(1).copy(catalog="one")
        s.accept(Page("one",0,1,true,listOf(pc)))
        s.append(listOf(pc),1)
        assertEquals(5,s.queue.map{it.key}.distinct().size)
        s.removeSource(false)
        assertEquals(filtered,s.queue.take(2))
        assertEquals(current,s.item)
        assertEquals(epoch,s.epoch)
        assertEquals(local.toSet(),s.queue.toSet())
        assertTrue(s.complete)
        val second=pc.copy(catalog="two")
        s.accept(Page("two",0,1,true,listOf(second)))
        s.append(listOf(second),1)
        assertFalse(s.queue.contains(pc))
        assertTrue(s.queue.contains(second))
        assertEquals(epoch,s.epoch)
        s.open(second)
        s.removeSource(false)
        assertTrue(s.item in local)
    }

    @Test fun independentMosaicAndReflow() {
        val board=MosaicState(4,1f)
        val local=(0..1).map{clip(it).copy(localUri="content://folder/$it")}
        val queue=local+(0..2).map{clip(it).copy(catalog="pc")}
        board.update(queue,null)
        val (a,b,c,d)=board.slots
        a.level=0.35f
        d.muted=true
        board.advance(c,0)
        board.advance(d,0)
        board.advance(d,0) // obsolete end from a released player
        assertEquals(1,d.generation)
        assertEquals(4,board.slots.map{it.file.key}.distinct().size)
        assertEquals(0f,d.gain)
        assertEquals(1f,b.gain)
        board.update(local,null)
        assertEquals(listOf(a,b),board.slots.toList())
        assertEquals(0,a.generation)
        assertEquals(0.35f,a.gain)
        board.advance(a,0)
        assertEquals(local.first(),a.file)
        board.update(queue,null)
        assertEquals(4,board.slots.size)
        assertSame(b,board.slots[1])
        assertEquals(0,b.generation)
    }

    @Test fun mosaicFillsEveryPixel() {
        for ((w,h) in listOf(1856 to 2160,968 to 2376,1920 to 1080)) {
            for(n in 1..24) {
                val cells=mosaicLayout(w,h,List(n){if(it%4==3)0.6 else 16.0/9})
                assertEquals(n,cells.size)
                assertEquals(w*h,cells.sumOf{it.width*it.height})
                cells.forEachIndexed { i, r ->
                    assertTrue(r.width>0 && r.height>0 && r.left>=0 && r.right<=w && r.top>=0 && r.bottom<=h)
                    assertTrue(cells.take(i).none{it.overlaps(r)})
                }
            }
        }
    }

    @Test fun videoEndModesAreIndependent() {
        val s=Session()
        assertEquals(VideoEnd.REPEAT,s.currentEnd)
        s.currentEnd=VideoEnd.HOLD
        s.auto=true
        assertEquals(VideoEnd.NEXT,s.currentEnd)
        s.currentEnd=VideoEnd.REPEAT
        s.auto=false
        assertEquals(VideoEnd.HOLD,s.currentEnd)
        assertEquals(VideoEnd.NEXT,s.mosaicEnd)
    }
    @Test fun holdNextAndRepeatAffectOnlyTheFinishedVideo() {
        val queue=listOf(clip(1),clip(2),clip(3).copy(video=false,name="photo.jpg"))
        val board=MosaicState(2,1f)
        board.update(queue,null)
        val (a,b)=board.slots
        board.finish(a,0,VideoEnd.HOLD)
        assertTrue(a.held)
        assertEquals(0,a.generation)
        board.replay(a)
        assertFalse(a.held)
        board.finish(a,1,VideoEnd.REPEAT)
        assertEquals(2,a.generation)
        assertEquals(queue[0],a.file)
        board.finish(a,2,VideoEnd.NEXT)
        assertEquals(queue[2],a.file)
        board.finish(a,3,VideoEnd.HOLD)
        assertEquals(queue[0],a.file)
        assertEquals(queue[1],b.file)
        assertEquals(0,b.generation)
    }
    @Test fun filtersCombine() {
        val f=Filter("CLIPE",FilterKind.VIDEOS,ShapeFilter.PORTRAIT,"mkv, .mp4","férias","Oculta",
            listOf("0,5","1","720","","","1280","30","40"))
        assertTrue(f.valid())
        assertTrue(f.accepts(clip(1)))
        assertFalse(f.accepts(clip(2).copy(duration=29999)))
        assertFalse(f.accepts(clip(3).copy(folder="Férias/Oculta")))
        assertFalse(f.accepts(clip(4).copy(width=1400)))
        assertFalse(f.copy(limits=List(8){if(it==0)"30" else "5"}).valid())
    }

    @Test fun unplayedSuffixOnly() {
        val cycle=Cycle(Random(42))
        cycle.reset((1..10).map(::clip),true)
        val start=List(4){ cycle.move(1,true)!! }
        cycle.add((11..20).map(::clip),true)
        assertEquals(start,cycle.list.take(4))
        assertEquals(start.last(),cycle.current)
        val end=List(16){cycle.move(1,true)!!}
        assertEquals(20,(start+end).distinct().size)
        val next=cycle.move(1,true)
        assertNotEquals(end.last(),next)
        assertEquals(end.last(),cycle.move(-1,true))
        assertEquals(next,cycle.move(1,true))
    }
    @Test fun mixedCycle() {
        val video=clip(0)
        val photo=clip(1).copy(name="frame.jpg",video=false)
        val gif=clip(2).copy(name="loop.gif",video=false)
        val cycle=Cycle()
        cycle.reset(listOf(video,photo,gif),false,photo)
        assertEquals(gif,cycle.move(1,false))
        assertEquals(photo,cycle.move(-1,false))
        assertEquals(video,cycle.move(-1,false))
        assertEquals(photo,cycle.move(1,false))
    }
    @Test fun galleryChoiceDoesNotSkipUnplayedClips() {
        val cycle=Cycle(Random(12))
        cycle.reset((0..19).map(::clip),true)
        val choice=cycle.list.last()
        cycle.select(choice,fromGallery=true,shuffle=true)
        assertEquals(0,cycle.pos)
        assertEquals(choice,cycle.current)
        assertEquals(20,(listOf(choice)+List(19){cycle.move(1,true)}).distinct().size)
    }

    @Test fun durationOnlyAppliesToVideos() {
        val filter=Filter(kind=FilterKind.VIDEOS,include="2025\\Férias",limits=List(8){if(it==6)"40" else if(it==7)"10" else ""})
        assertFalse(filter.valid())
        assertTrue(filter.copy(kind=FilterKind.ALL).valid())
        assertTrue(filter.copy(kind=FilterKind.ALL).accepts(clip(0)))
        val max=filter.copy(limits=List(8){if(it==7)"60" else ""})
        assertFalse(max.accepts(clip(1).copy(duration=0)))
        assertTrue(max.accepts(clip(1)))
        assertFalse(filter.copy(limits=List(8){"Infinity"}).valid())
    }

    @Test fun waitForPendingCompatibilityAndNewPages() {
        val s=Session()
        s.accept(Page("one",0,1,false,listOf(clip(1))))
        s.append(listOf(clip(1)),1)
        s.open(clip(1))
        val epoch=s.epoch
        s.move(1)
        s.accept(Page("one",1,3,true,listOf(clip(2),clip(3))))
        s.append(emptyList(),1)
        assertEquals(epoch,s.epoch)
        assertFalse(s.complete)
        s.append(listOf(clip(3)),1)
        assertTrue(s.complete)
        assertEquals(clip(3),s.item)
        s.move(1)
        assertEquals(clip(1),s.item)
    }

    @Test fun changingFolderResetsPlaybackAndFilters() {
        val s=Session()
        s.accept(Page("one",0,1,false,listOf(clip(1))))
        s.append(listOf(clip(1)),1)
        s.applyFilter(Filter(kind=FilterKind.VIDEOS))
        s.open(clip(1))
        s.move(1)
        s.panel="filter"
        s.accept(Page("two",0,1,true,listOf(clip(2))))
        s.append(listOf(clip(2)),1)
        assertNull(s.item)
        assertEquals(Filter(),s.filter)
        assertEquals("",s.panel)
        assertEquals(listOf(clip(2)),s.visible)
        assertEquals(s.visible,s.queue)
    }
    @Test fun localAddresses() {
        assertEquals("http://192.168.1.9:48765",endpoint("192.168.1.9"))
        assertEquals("http://172.16.0.1:9000",endpoint("http://172.16.0.1:9000/"))
        for(input in listOf("example.org","192.168.1.8/path","172.32.0.1","127.0.0.1:80","10.0.0.1:99999","8.8.8.8"))
            assertNull(endpoint(input))
    }
}
