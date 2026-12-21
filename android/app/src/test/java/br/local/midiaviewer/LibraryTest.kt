package br.local.midiaviewer

import kotlin.random.Random
import org.junit.Assert.*
import org.junit.Test

class LibraryTest {
    private fun clip(id:Int) = Media(id,"Clipe $id.MP4","2025/Férias",true,1048576,720,1280,35000,"AVC")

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
