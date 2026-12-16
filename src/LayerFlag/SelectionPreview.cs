using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.DirectContext3D;
using Autodesk.Revit.DB.ExternalService;
using Autodesk.Revit.UI;
namespace ARV.LayerFlag
{
    // Существует только во время выбора. Все данные модели читаются в UI-потоке;
    // RenderScene получает готовые неизменяемые точки, без обращения к элементам.
    internal sealed class SelectionPreview : IDirectContext3DServer, IDisposable
    {
        private sealed class Scene
        {
            public SelectionFrame[] Selected=new SelectionFrame[0]; public SelectionFrame Hover;
            public IEnumerable<SelectionFrame> Frames => Hover==null ? Selected : Selected.Concat(new[]{Hover});
        }
        private sealed class Batch : IDisposable
        {
            public readonly VertexBuffer Vertices; public readonly IndexBuffer Indices;
            public readonly VertexFormat Format; public readonly EffectInstance Effect;
            private readonly int vertexCount,indexCount,lineCount;
            public Batch(SelectionFrame[] frames,ISet<string> selected)
            {
                vertexCount=frames.Length*4; lineCount=frames.Length*4; indexCount=lineCount*2;
                try
                {
                    Vertices=new VertexBuffer(vertexCount*VertexPositionColored.GetSizeInFloats());
                    Vertices.Map(vertexCount*VertexPositionColored.GetSizeInFloats());
                    try
                    {
                        var stream=Vertices.GetVertexStreamPositionColored();
                        foreach(var frame in frames)
                        {
                            var color=selected.Contains(frame.Key)?new ColorWithTransparency(38,176,94,0):new ColorWithTransparency(245,158,11,0);
                            foreach(var point in frame.Corners)stream.AddVertex(new VertexPositionColored(point,color));
                        }
                    }
                    finally { Vertices.Unmap(); }
                    Indices=new IndexBuffer(indexCount); Indices.Map(indexCount);
                    try
                    {
                        var stream=Indices.GetIndexStreamLine();
                        for(int i=0;i<frames.Length;i++) for(int j=0;j<4;j++) stream.AddLine(new IndexLine(i*4+j,i*4+(j+1)%4));
                    }
                    finally { Indices.Unmap(); }
                    Format=new VertexFormat(VertexFormatBits.PositionColored); Effect=new EffectInstance(VertexFormatBits.PositionColored);
                }
                catch { Dispose(); throw; }
            }
            public bool Valid => Vertices.IsValid() && Indices.IsValid();
            public void Draw()=>DrawContext.FlushBuffer(Vertices,vertexCount,Indices,indexCount,Format,Effect,PrimitiveType.LineList,0,lineCount);
            public void Dispose(){Effect?.Dispose();Format?.Dispose();Indices?.Dispose();Vertices?.Dispose();}
        }
        private readonly UIDocument ui;
        private readonly Document document;
        private readonly View view;
        private readonly int viewId;
        private readonly Guid id=Guid.NewGuid();
        private readonly MultiServerService service;
        private readonly Dictionary<string,SelectionFrame> frames=new Dictionary<string,SelectionFrame>(StringComparer.Ordinal);
        private readonly object renderLock=new object();
        private readonly List<Batch> batches=new List<Batch>();
        private Scene scene=new Scene(),rendered;
        private string hoverKey;
        private volatile bool disposed;
        private ExceptionDispatchInfo failure;
        public SelectionPreview(UIDocument document)
        {
            ui=document; this.document=ui.Document; view=this.document.ActiveView; viewId=view.Id.IntegerValue;
            service=ExternalServiceRegistry.GetService(GetServiceId()) as MultiServerService;
            if(service==null)throw new InvalidOperationException("Revit не предоставил сервис временной подсветки элементов.");
            service.AddServer(this);
            try { service.SetActiveServers(service.GetActiveServerIds().Concat(new[]{id}).Distinct().ToList()); }
            catch { service.RemoveServer(id); throw; }
        }
        private SelectionFrame Frame(FlagSource source)
        {
            SelectionFrame frame;
            if(!frames.TryGetValue(source.Key,out frame)){frame=SelectionFrame.Create(source,view);frames.Add(source.Key,frame);}
            return frame;
        }
        // Исключения в ISelectionFilter Revit скрывает. Сохраняем их, чтобы выйти
        // из выбора с исходной ошибкой, в том числе RegenerationFailed.
        private void Record(Exception error)=>Interlocked.CompareExchange(ref failure,ExceptionDispatchInfo.Capture(error),null);
        public void ThrowIfFailed(){var error=Volatile.Read(ref failure);if(error!=null)error.Throw();}
        public void Hover(FlagSource source)
        {
            if(disposed || Volatile.Read(ref failure)!=null || hoverKey==source?.Key)return;
            try
            {
                hoverKey=source?.Key; var current=Volatile.Read(ref scene);
                var frame=source==null || current.Selected.Any(f=>f.Key==source.Key)?null:Frame(source);
                Volatile.Write(ref scene,new Scene{Selected=current.Selected,Hover=frame});ui.RefreshActiveView();
            }
            catch(Exception error){Record(error);}
        }
        public void SetSelected(IEnumerable<FlagSource> sources)
        {
            try
            {
                hoverKey=null;
                Volatile.Write(ref scene,new Scene{Selected=sources.Select(Frame).Where(f=>f!=null).ToArray()});ui.RefreshActiveView();
            }
            catch(Exception error){Record(error);}
        }
        public Guid GetServerId()=>id;
        public string GetVendorId()=>"ARV";
        public string GetName()=>"ARV LayerFlag selection preview";
        public string GetDescription()=>"Temporary whole-element frames during mixed host/link selection";
        public ExternalServiceId GetServiceId()=>ExternalServices.BuiltInExternalServices.DirectContext3DService;
        public string GetApplicationId()=>"";
        public string GetSourceId()=>"";
        public bool UsesHandles()=>false;
        public bool UseInTransparentPass(View target)=>false;
        public bool CanExecute(View target)=>!disposed && Volatile.Read(ref failure)==null && target.Document.Equals(document) && target.Id.IntegerValue==viewId && Volatile.Read(ref scene).Frames.Any();
        public Outline GetBoundingBox(View target)
        {
            var points=Volatile.Read(ref scene).Frames.SelectMany(f=>f.Corners).ToList();
            if(points.Count==0)return new Outline(XYZ.Zero,XYZ.Zero);
            return new Outline(new XYZ(points.Min(p=>p.X),points.Min(p=>p.Y),points.Min(p=>p.Z)),new XYZ(points.Max(p=>p.X),points.Max(p=>p.Y),points.Max(p=>p.Z)));
        }
        public void RenderScene(View target,DisplayStyle style)
        {
            lock(renderLock)
            {
                if(disposed || Volatile.Read(ref failure)!=null)return;
                try
                {
                    var current=Volatile.Read(ref scene);
                    if(!ReferenceEquals(current,rendered) || batches.Any(b=>!b.Valid))
                    {
                        foreach(var batch in batches)batch.Dispose();batches.Clear();rendered=null;
                        var all=current.Frames.ToArray();var selected=new HashSet<string>(current.Selected.Select(f=>f.Key),StringComparer.Ordinal);
                        // 2000 рамок = 8000 вершин: остаёмся внутри 16-битного индекса.
                        for(int i=0;i<all.Length;i+=2000)batches.Add(new Batch(all.Skip(i).Take(2000).ToArray(),selected));
                        rendered=current;
                    }
                    foreach(var batch in batches)batch.Draw();
                }
                catch(Exception error){Record(error);}
            }
        }
        public void Dispose()
        {
            if(disposed)return;disposed=true;Volatile.Write(ref scene,new Scene());
            try { service.SetActiveServers(service.GetActiveServerIds().Where(server=>server!=id).ToList()); }
            catch(Exception error){Record(error);}
            finally
            {
                try { service.RemoveServer(id); }catch(Exception error){Record(error);}
                lock(renderLock)
                {
                    foreach(var batch in batches)try{batch.Dispose();}catch(Exception error){Record(error);}batches.Clear();
                }
                try { if(document.IsValidObject)ui.RefreshActiveView(); }catch(Exception error){Record(error);}
            }
        }
    }
}
