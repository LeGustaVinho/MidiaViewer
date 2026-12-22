package br.local.midiaviewer

import androidx.compose.ui.unit.IntRect
import kotlin.math.*

// Compare rows and columns, keeping playlist order within each strip. Penalize crop
// and uneven tile areas, so a single portrait cannot take over a whole landscape row.
internal fun mosaicLayout(width:Int, height:Int, ratios:List<Double>):List<IntRect> {
    val n=ratios.size
    if (n==0) return emptyList()
    if (width<=0 || height<=0) return List(n){IntRect.Zero}
    var best=emptyList<IntRect>()
    var lowest=Double.MAX_VALUE
    for (vertical in listOf(false,true)) {
        val span=if(vertical) height else width
        val depth=if(vertical) width else height
        val weights=ratios.map { it.coerceIn(0.35,3.0).pow(if(vertical) -0.8 else 0.8) }
        for (groups in 1..n) {
            val bounds=IntArray(groups+1) { (it*n+groups/2)/groups }
            val sums=DoubleArray(groups) { weights.subList(bounds[it],bounds[it+1]).sum() }
            val total=sums.sumOf { 1/it }
            val cells=ArrayList<IntRect>(n)
            var offset=0.0
            var cost=0.0
            for (g in 0 until groups) {
                val edge=offset+1/(sums[g]*total)
                var start=0.0
                for (i in bounds[g] until bounds[g+1]) {
                    val end=start+weights[i]/sums[g]
                    val x=(start*span).roundToInt()
                    val y=(offset*depth).roundToInt()
                    val right=(end*span).roundToInt()
                    val bottom=(edge*depth).roundToInt()
                    val rect=if(vertical) IntRect(y,x,bottom,right) else IntRect(x,y,right,bottom)
                    val ratio=rect.width.coerceAtLeast(1).toDouble()/rect.height.coerceAtLeast(1)
                    val area=rect.width.toDouble()*rect.height*n/(width.toDouble()*height)
                    cost+=abs(ln(ratio/ratios[i])) + 0.48*abs(ln(area.coerceAtLeast(0.001)))
                    cells.add(rect)
                    start=end
                }
                offset=edge
            }
            if(cost<lowest) {lowest=cost;best=cells}
        }
    }
    return best
}
