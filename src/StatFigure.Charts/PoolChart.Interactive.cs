using System.Globalization;
using System.Text;
using Avalonia;
using StatFigure.Charts.Rendering;
using StatFigure.Core.Charts.PoolPlot;

namespace StatFigure.Charts;

/// <summary>
/// Interactive pointer-over layer embedded in vector exports: pre-rendered hover variants, hidden detail cards and a
/// small hit-testing script. Browsers run the script for the hover effect; viewers without scripting show the static chart.
/// </summary>
public sealed partial class PoolChart
{
    private const string ShadowFilterId = "sf-shadow";

    private readonly List<ExportMarkerHit> _exportMarkerHits = [];

    private readonly record struct ExportMarkerHit(int SubjectIndex, int MarkerIndex, double X, double Y, double Radius);

    private void DrawInteractiveOverlay(
        IChartSurface surface,
        IInteractiveSurface interactive,
        PoolPlotData data,
        double width,
        double height)
    {
        interactive.AddDefinition(
            $"<filter id=\"{ShadowFilterId}\" x=\"-20%\" y=\"-20%\" width=\"140%\" height=\"160%\">"
            + "<feDropShadow dx=\"0\" dy=\"8\" stdDeviation=\"10\" flood-color=\"#0F172A\" flood-opacity=\"0.19\"/></filter>");

        // Invisible reference element carrying the chart's user-space-to-screen transform for the script.
        using (interactive.PushAttributeGroup("class=\"sf-ref\" opacity=\"0\" pointer-events=\"none\" aria-hidden=\"true\""))
        {
            surface.DrawRectangle(HoverBandBrush, null, new RoundedRect(new Rect(0d, 0d, 1d, 1d), 0d));
        }

        var subjects = data.Subjects;
        for (var i = 0; i < subjects.Count; i++)
        {
            var card = BuildSubjectCard(data, subjects[i]);
            using (interactive.PushAttributeGroup(
                       $"class=\"sf-tip-subject\" data-sf-row=\"{i}\" data-sf-w=\"{Num(card.Width)}\" data-sf-h=\"{Num(card.Height)}\" display=\"none\" pointer-events=\"none\" filter=\"url(#{ShadowFilterId})\""))
            {
                PaintTooltipCard(surface, card, 0d, 0d);
            }
        }

        foreach (var hit in _exportMarkerHits)
        {
            var subject = subjects[hit.SubjectIndex];
            var card = BuildMarkerCard(data, subject, subject.Markers[hit.MarkerIndex]);
            using (interactive.PushAttributeGroup(
                       $"class=\"sf-tip-marker\" data-sf-row=\"{hit.SubjectIndex}\" data-sf-marker=\"{hit.MarkerIndex}\" data-sf-w=\"{Num(card.Width)}\" data-sf-h=\"{Num(card.Height)}\" display=\"none\" pointer-events=\"none\" filter=\"url(#{ShadowFilterId})\""))
            {
                PaintTooltipCard(surface, card, 0d, 0d);
            }
        }

        var geometry = BuildGeometryJson(subjects.Count, _contentTop, _rowHeight, width, height);
        interactive.AppendMarkup(BuildInteractionScript(geometry));
    }

    private string BuildGeometryJson(int rows, double top, double step, double width, double height)
    {
        var sb = new StringBuilder();
        sb.Append("{\"rows\":").Append(rows.ToString(CultureInfo.InvariantCulture))
            .Append(",\"top\":").Append(Num(top))
            .Append(",\"step\":").Append(Num(step))
            .Append(",\"width\":").Append(Num(width))
            .Append(",\"height\":").Append(Num(height))
            .Append(",\"markers\":[");
        for (var i = 0; i < _exportMarkerHits.Count; i++)
        {
            if (i > 0)
            {
                sb.Append(',');
            }

            var hit = _exportMarkerHits[i];
            sb.Append("{\"row\":").Append(hit.SubjectIndex.ToString(CultureInfo.InvariantCulture))
                .Append(",\"index\":").Append(hit.MarkerIndex.ToString(CultureInfo.InvariantCulture))
                .Append(",\"x\":").Append(Num(hit.X))
                .Append(",\"y\":").Append(Num(hit.Y))
                .Append(",\"radius\":").Append(Num(hit.Radius))
                .Append('}');
        }

        sb.Append("]}");
        return sb.ToString();
    }

    private static string Num(double value)
        => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string BuildInteractionScript(string geometry)
    {
        var sb = new StringBuilder(4096);
        sb.Append("<script type=\"text/javascript\">//<![CDATA[\n");
        sb.Append("(function(){var G=").Append(geometry).Append(";\n");
        sb.Append(InteractionScript);
        sb.Append("\n//]]></script>");
        return sb.ToString();
    }

    private const string InteractionScript = """
        var S=document.currentScript;
        var svg=null;
        if(S){svg=S.ownerSVGElement||(S.parentNode&&S.parentNode.ownerSVGElement)||(S.parentNode&&S.parentNode.nodeName==='svg'?S.parentNode:null);}
        if(!svg){svg=document.querySelector('svg');}
        if(!svg){return;}
        function all(c){return Array.prototype.slice.call(svg.querySelectorAll('.'+c));}
        function byRow(list){var m={};for(var i=0;i<list.length;i++){m[list[i].getAttribute('data-sf-row')]=list[i];}return m;}
        var bandR=byRow(all('sf-band')),bodyR=byRow(all('sf-body')),lidR=byRow(all('sf-lid')),lhvR=byRow(all('sf-lhv')),vidR=byRow(all('sf-vid')),vhvR=byRow(all('sf-vhv')),subTipR=byRow(all('sf-tip-subject'));
        var mEls=all('sf-marker'),mIdle=[],mHov=[],mKey=[],mTips=all('sf-tip-marker'),mTipByKey={};
        for(var i=0;i<mEls.length;i++){var el=mEls[i];mKey.push(el.getAttribute('data-sf-row')+':'+el.getAttribute('data-sf-marker'));mIdle.push(el.querySelector('.sf-m-idle'));mHov.push(el.querySelector('.sf-m-hov'));}
        for(var i=0;i<mTips.length;i++){var t=mTips[i];mTipByKey[t.getAttribute('data-sf-row')+':'+t.getAttribute('data-sf-marker')]=t;}
        function show(el,on){if(!el){return;}if(on){el.removeAttribute('display');}else{el.setAttribute('display','none');}}
        var hoverRow=-1,hoverKey=null;
        function render(){
          for(var r=0;r<G.rows;r++){
            var h=(r===hoverRow);
            show(bandR[r],h);
            var b=bodyR[r];
            if(b){b.setAttribute('opacity',hoverRow<0?'1':(h?'1':'0.42'));}
            show(lidR[r],!h);
            show(lhvR[r],h);
            show(vidR[r],!h);
            show(vhvR[r],h);
            show(subTipR[r],h&&hoverKey===null);
          }
          for(var i=0;i<mEls.length;i++){var on=(mKey[i]===hoverKey);show(mIdle[i],!on);show(mHov[i],on);}
          for(var k in mTipByKey){show(mTipByKey[k],k===hoverKey);}
        }
        var refEl=svg.querySelector('.sf-ref');
        var pt=null;
        function local(e){
          if(svg.createSVGPoint){
            if(!pt){pt=svg.createSVGPoint();}
            pt.x=e.clientX;pt.y=e.clientY;
            if(refEl&&refEl.getScreenCTM){
              try{var m=refEl.getScreenCTM();if(m){var p=pt.matrixTransform(m.inverse());return {x:p.x,y:p.y};}}catch(err){}
            }
          }
          var b=svg.getBoundingClientRect(),vb=svg.viewBox&&svg.viewBox.baseVal;
          if(vb&&vb.width>0&&b.width>0){return {x:(e.clientX-b.left)*vb.width/b.width+vb.x,y:(e.clientY-b.top)*vb.height/b.height+vb.y};}
          return {x:e.clientX-b.left,y:e.clientY-b.top};
        }
        function hitRow(p){
          if(G.step<=0){return -1;}
          if(p.x<0||p.x>G.width||p.y<G.top||p.y>=G.top+G.step*G.rows){return -1;}
          var r=Math.floor((p.y-G.top)/G.step);
          return r>=0&&r<G.rows?r:-1;
        }
        function hitMarker(p,row){
          if(row<0||!G.markers||!G.markers.length){return null;}
          var best=null,bd=1e18;
          for(var i=0;i<G.markers.length;i++){
            var m=G.markers[i];
            if(m.row!==row){continue;}
            var dx=p.x-m.x,dy=p.y-m.y,d=dx*dx+dy*dy;
            var rad=(hoverKey===m.row+':'+m.index)?m.radius*1.3:m.radius;
            var reach=rad+4;
            if(d<=reach*reach&&d<bd){bd=d;best=m;}
          }
          return best;
        }
        function placeTip(tip,anchorY,px){
          if(!tip){return;}
          var w=+tip.getAttribute('data-sf-w'),h=+tip.getAttribute('data-sf-h');
          var x=px+18;
          if(x+w>G.width-8){x=px-18-w;}
          x=Math.max(8,Math.min(x,Math.max(8,G.width-w-8)));
          var y=Math.max(8,Math.min(anchorY-h/2,Math.max(8,G.height-h-8)));
          tip.setAttribute('transform','translate('+x.toFixed(2)+' '+y.toFixed(2)+')');
        }
        function update(e){
          var p=local(e),row=hitRow(p),m=hitMarker(p,row),key=m?m.row+':'+m.index:null;
          if(row!==hoverRow||key!==hoverKey){
            hoverRow=row;hoverKey=key;render();
            if(svg.style){svg.style.cursor=m?'pointer':'';}
          }
          if(hoverRow>=0){
            if(m){placeTip(mTipByKey[hoverKey],m.y,p.x);}
            else{placeTip(subTipR[hoverRow],G.top+(hoverRow+0.5)*G.step,p.x);}
          }
        }
        function leave(){
          if(hoverRow===-1&&hoverKey===null){return;}
          hoverRow=-1;hoverKey=null;render();
          if(svg.style){svg.style.cursor='';}
        }
        svg.addEventListener('pointermove',update);
        svg.addEventListener('pointerdown',update);
        svg.addEventListener('pointerleave',leave);
        svg.addEventListener('pointercancel',leave);
        })();
        """;
}
