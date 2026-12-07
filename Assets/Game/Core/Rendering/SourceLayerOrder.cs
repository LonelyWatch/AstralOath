using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace AstralOath.Client.Core.Rendering
{
    public readonly struct SourceLayerAnchor : IEquatable<SourceLayerAnchor>
    {
        public readonly int Layer, Order, Queue;
        public SourceLayerAnchor(int layer, int order, int queue) { Layer=layer;Order=order;Queue=queue; }
        public bool Equals(SourceLayerAnchor other) => Layer==other.Layer && Order==other.Order && Queue==other.Queue;
        public override bool Equals(object value) => value is SourceLayerAnchor other && Equals(other);
        public override int GetHashCode() => (Layer*397 ^ Order)*397 ^ Queue;
    }
    public readonly struct SourceLayerBand
    {
        internal readonly bool Relative; internal readonly int Layer,Order;
        SourceLayerBand(bool relative,int layer,int order){Relative=relative;Layer=layer;Order=order;}
        public static SourceLayerBand AtOwnerOffset(int offset) => new SourceLayerBand(true,0,offset);
        public static SourceLayerBand Fixed(int layer,int order) => new SourceLayerBand(false,layer,order);
        internal SourceLayerAnchor Resolve(SourceLayerAnchor anchor) => new SourceLayerAnchor(Relative?anchor.Layer:Layer,Relative?anchor.Order+Order:Order,anchor.Queue);
    }

    // CPU ordering and private-material leases only. No transforms, render passes,
    // body materials, camera clocks or asset ownership are acquired by this helper.
    public sealed class SourceLayerOrder : IDisposable
    {
        const int MinimumQueue=2501,MaximumQueue=4999;
        readonly List<Owner> owners=new List<Owner>();
        readonly List<Invocation> invocations=new List<Invocation>();
        readonly List<Entry> entries=new List<Entry>();
        readonly Dictionary<Material,MaterialState> originals=new Dictionary<Material,MaterialState>();
        readonly List<Material> scratch=new List<Material>();
        long nextArrival; bool dirty,disposed;
        sealed class MaterialState { internal int Queue; internal readonly HashSet<Entry> Claims=new HashSet<Entry>(); }
        internal sealed class Entry
        {
            internal Node Node; internal Renderer Renderer; internal Func<Material,bool> Owns; internal SourceLayerBand Legacy;
            internal readonly HashSet<Material> Materials=new HashSet<Material>();
            internal bool Safe,Dormant; internal int Queue; internal SourceLayerAnchor Target;
            internal Func<SourceLayerAnchor?> ExternalPlane; internal SourceLayerAnchor? ExternalAnchor; internal bool ExternalRejected;
        }
        public sealed class Owner
        {
            internal readonly SourceLayerOrder Domain; internal readonly object Key; internal readonly Func<Renderer> Provider;
            internal readonly SourceLayerAnchor Fallback; internal readonly Action<string> Report;
            internal readonly HashSet<string> Warnings=new HashSet<string>(StringComparer.Ordinal);
            internal readonly HashSet<Material> BodyMaterials=new HashSet<Material>();
            internal readonly long Arrival; internal SourceLayerAnchor Anchor; internal Renderer Body; internal int References; internal bool Compatible=true;
            internal Owner(SourceLayerOrder domain,object key,Func<Renderer> provider,SourceLayerAnchor fallback,Action<string> report)
            { Domain=domain;Key=key;Provider=provider;Fallback=fallback;Anchor=fallback;Report=report;Arrival=domain.nextArrival++; }
            internal void Warn(string message)=>Warn(message,message);
            internal void Warn(string category,string message){if(Warnings.Add(category))Report?.Invoke(message);}
            public SourceLayerAnchor CurrentAnchor => Anchor;
            public void Refresh()
            {
                var current=Provider?.Invoke();var anchor=Provider==null?Fallback:Anchor;bool compatible=Compatible;
                if(current)
                {
                    compatible=true;
                    Domain.scratch.Clear();current.GetSharedMaterials(Domain.scratch);
                    if(!BodyMaterials.SetEquals(Domain.scratch)){BodyMaterials.Clear();BodyMaterials.UnionWith(Domain.scratch);Domain.dirty=true;}
                    if(Domain.scratch.Count==0 || Domain.scratch.Any(m=>!m) || Domain.scratch.Any(m=>m.renderQueue!=Domain.scratch[0].renderQueue))
                    {
                        compatible=false;anchor=new SourceLayerAnchor(current.sortingLayerID,current.sortingOrder,Fallback.Queue);
                        Warn("Source layer owner has no single verified body material queue; retaining legacy effect ordering.");
                    }
                    else anchor=new SourceLayerAnchor(current.sortingLayerID,current.sortingOrder,Domain.scratch[0].renderQueue);
                }
                else if(BodyMaterials.Count!=0){BodyMaterials.Clear();Domain.dirty=true;}
                if(!ReferenceEquals(Body,current)||!Anchor.Equals(anchor)||Compatible!=compatible){Body=current;Anchor=anchor;Compatible=compatible;Domain.dirty=true;}
            }
        }
        public sealed class Invocation : IDisposable
        {
            internal readonly SourceLayerOrder Domain; internal readonly Owner Owner; internal readonly long Arrival;
            internal readonly float? Local,Global; internal readonly List<Node> Nodes=new List<Node>(); internal bool Ended;
            internal Invocation(SourceLayerOrder domain,Owner owner,float? local,float? global)
            {Domain=domain;Owner=owner;Local=local;Global=global;Arrival=domain.nextArrival++;owner.References++;}
            public void Dispose()
            {
                if(Ended)return;Ended=true;
                foreach(var entry in Domain.entries.Where(e=>ReferenceEquals(e.Node.Invocation,this)).ToArray())Domain.Release(entry);
                Domain.invocations.Remove(this);Nodes.Clear();Owner.References--;
                if(Owner.References==0)Domain.owners.Remove(Owner);Domain.dirty=true;
            }
        }
        public sealed class Node
        {
            internal readonly Invocation Invocation; internal readonly int Index; internal readonly long Arrival;
            internal readonly float Local; internal readonly float? Global; internal Node Parent;
            internal readonly List<Node> Children=new List<Node>();
            internal Node(Invocation invocation,int index,float local,float? global)
            {Invocation=invocation;Index=index;Local=local;Global=global;Arrival=invocation.Domain.nextArrival++;}
        }
        sealed class Lease : IDisposable
        {
            SourceLayerOrder domain;Entry entry;
            internal Lease(SourceLayerOrder domain,Entry entry){this.domain=domain;this.entry=entry;}
            public void Dispose(){if(domain==null)return;domain.Release(entry);domain=null;entry=null;}
        }
        sealed class Row
        {
            internal Entry Entry;internal SourceLayerAnchor Band;internal bool Before;internal float Global;internal long Rank;
        }
        public Owner CreateOwner(object callerOwnerKey,Func<Renderer> borrowedBodyProvider,SourceLayerAnchor fallback,Action<string> diagnostic)
        {
            Check();if(callerOwnerKey==null)throw new ArgumentNullException(nameof(callerOwnerKey));
            var owner=owners.FirstOrDefault(o=>ReferenceEquals(o.Key,callerOwnerKey));
            if(owner==null){owner=new Owner(this,callerOwnerKey,borrowedBodyProvider,fallback,diagnostic);owners.Add(owner);}
            owner.Refresh();return owner;
        }
        public Invocation Begin(Owner owner,float? invocationLocalZ,float? invocationGlobalZ)
        {
            Check();if(owner==null||!ReferenceEquals(owner.Domain,this))throw new ArgumentException("Source layer owner belongs to another domain.");
            Finite(invocationLocalZ);Finite(invocationGlobalZ);
            if(!owners.Contains(owner))owners.Add(owner);
            var invocation=new Invocation(this,owner,invocationLocalZ,invocationGlobalZ);invocations.Add(invocation);dirty=true;return invocation;
        }
        public Node AddPrimitive(Invocation invocation,int sourceIndex,float localZ,float? explicitGlobalZ)
        {
            Check();if(invocation==null||!ReferenceEquals(invocation.Domain,this)||invocation.Ended)throw new ArgumentException("Source invocation is not live.");
            if(sourceIndex<0)throw new ArgumentOutOfRangeException(nameof(sourceIndex));Finite(localZ);Finite(explicitGlobalZ);
            var node=new Node(invocation,sourceIndex,localZ,explicitGlobalZ);invocation.Nodes.Add(node);dirty=true;return node;
        }
        public void Attach(Node child,Node validatedParent)
        {
            Check();if(child==null||validatedParent==null||!ReferenceEquals(child.Invocation,validatedParent.Invocation))throw new ArgumentException("Source attachment must stay inside its invocation.");
            for(var parent=validatedParent;parent!=null;parent=parent.Parent)if(ReferenceEquals(parent,child))throw new ArgumentException("Source layer attachment cycle.");
            if(ReferenceEquals(child.Parent,validatedParent))return;
            child.Parent?.Children.Remove(child);child.Parent=validatedParent;validatedParent.Children.Add(child);dirty=true;
        }
        public IDisposable RegisterOwned(Node node,Renderer renderer,Func<Material,bool> materialOwnerPredicate,SourceLayerBand existingExplicitGlobalBand) =>
            RegisterOwnedInternal(node,renderer,materialOwnerPredicate,existingExplicitGlobalBand,null);
        // Optional externally verified renderer plane; Legacy remains the only rollback state.
        public IDisposable RegisterOwnedWithExternalPlane(Node node,Renderer renderer,Func<Material,bool> materialOwnerPredicate,SourceLayerBand existingExplicitGlobalBand,Func<SourceLayerAnchor?> sourcePlane) =>
            RegisterOwnedInternal(node,renderer,materialOwnerPredicate,existingExplicitGlobalBand,sourcePlane??throw new ArgumentNullException(nameof(sourcePlane)));
        IDisposable RegisterOwnedInternal(Node node,Renderer renderer,Func<Material,bool> materialOwnerPredicate,SourceLayerBand existingExplicitGlobalBand,Func<SourceLayerAnchor?> sourcePlane)
        {
            Check();if(node==null||!ReferenceEquals(node.Invocation.Domain,this)||node.Invocation.Ended)throw new ArgumentException("Source primitive is not live.");
            if(!renderer)throw new ArgumentNullException(nameof(renderer));
            if(materialOwnerPredicate==null)throw new ArgumentNullException(nameof(materialOwnerPredicate));
            if(entries.Any(e=>ReferenceEquals(e.Renderer,renderer)))throw new InvalidOperationException("A renderer already has a source layer registration.");
            node.Invocation.Owner.Refresh();
            if(ReferenceEquals(renderer,node.Invocation.Owner.Body))
            {
                node.Invocation.Owner.Warn("Borrowed body renderer cannot be registered as an owned source effect.");
                return new Lease(null,null);
            }
            var entry=new Entry{Node=node,Renderer=renderer,Owns=materialOwnerPredicate,Legacy=existingExplicitGlobalBand,ExternalPlane=sourcePlane};
            entries.Add(entry);dirty=true;Refresh();return new Lease(this,entry);
        }
        public void Refresh()
        {
            if(disposed)return;
            foreach(var owner in owners.ToArray())owner.Refresh();
            owners.RemoveAll(owner=>owner.References==0);
            foreach(var entry in entries.ToArray())
            {
                bool safe=entry.Renderer && !ReferenceEquals(entry.Renderer,entry.Node.Invocation.Owner.Body);
                scratch.Clear();if(entry.Renderer)entry.Renderer.GetSharedMaterials(scratch);
                var filter=entry.Renderer is MeshRenderer?entry.Renderer.GetComponent<MeshFilter>():null;
                var mesh=filter?filter.sharedMesh:null;
                bool dormant=scratch.Count==0&&mesh&&mesh.vertexCount==0;
                if(entry.Dormant!=dormant){entry.Dormant=dormant;dirty=true;}
                if(scratch.Count==0&&!dormant)safe=false;
                foreach(var old in entry.Materials.Where(m=>!scratch.Contains(m)).ToArray())
                {
                    if(originals.TryGetValue(old,out var previous))
                    {
                        if(old&&entry.Owns(old)&&!Persistent(old)&&!BodyMaterial(old))old.renderQueue=previous.Queue;
                        previous.Claims.Remove(entry);if(previous.Claims.Count==0)originals.Remove(old);
                    }
                    entry.Materials.Remove(old);dirty=true;
                }
                foreach(var material in scratch)
                {
                    if(!material||!entry.Owns(material)||Persistent(material)||BodyMaterial(material)){safe=false;continue;}
                    if(!entry.Materials.Add(material))continue;
                    if(!originals.TryGetValue(material,out var state))originals.Add(material,state=new MaterialState{Queue=material.renderQueue});
                    state.Claims.Add(entry);dirty=true;
                }
                if(entry.Safe!=safe){entry.Safe=safe;dirty=true;}
                SourceLayerAnchor? external=null;bool rejected=false;
                if(!dormant&&entry.ExternalPlane!=null)
                {
                    try
                    {
                        external=entry.ExternalPlane();
                        if(external.HasValue)
                        {
                            var legacy=entry.Legacy.Resolve(entry.Node.Invocation.Owner.Anchor);
                            if(!entry.Node.Global.HasValue||entry.Node.Global.Value<=0||external.Value.Layer!=legacy.Layer||
                                external.Value.Queue<MinimumQueue||external.Value.Queue>MaximumQueue)
                                throw new InvalidOperationException("External source plane has an unverified global, layer or transparent queue.");
                        }
                    }
                    catch(Exception error)
                    {
                        external=null;rejected=true;
                        entry.Node.Invocation.Owner.Warn("external-plane-rejected","External source plane rejected: "+error.Message+" This sorting domain retains its external effects in their legacy state.");
                    }
                }
                if(!Nullable.Equals(entry.ExternalAnchor,external)||entry.ExternalRejected!=rejected)
                {entry.ExternalAnchor=external;entry.ExternalRejected=rejected;dirty=true;}
            }
            if(!dirty){ApplyKnown();return;}
            dirty=false;
            var rows=BuildRows();var rowMap=rows.ToDictionary(r=>r.Entry);
            foreach(var entry in entries)if(!rowMap.ContainsKey(entry)){Restore(entry);entry.Queue=0;}
            foreach(var band in rows.GroupBy(r=>r.Band))
            {
                var before=band.Where(r=>r.Before).OrderBy(r=>r.Global).ThenBy(r=>r.Entry.Node.Invocation.Owner.Arrival).ThenBy(r=>r.Rank).ToArray();
                var after=band.Where(r=>!r.Before).OrderBy(r=>r.Global).ThenBy(r=>r.Entry.Node.Invocation.Owner.Arrival).ThenBy(r=>r.Rank).ToArray();
                bool valid=band.Key.Queue-before.Length>=MinimumQueue&&band.Key.Queue+after.Length<=MaximumQueue&&
                    band.All(r=>r.Entry.Safe&&r.Entry.Materials.All(m=>m&&r.Entry.Owns(m)&&originals[m].Claims.Count==1&&!Persistent(m)));
                if(!valid)
                {
                    foreach(var row in band){Restore(row.Entry);row.Entry.Queue=0;row.Entry.Node.Invocation.Owner.Warn("Source layer band cannot safely own every material or fit transparent queue capacity; the whole band retains its legacy state.");}
                    continue;
                }
                for(int i=0;i<before.Length;i++)Set(before[i],band.Key.Queue-before.Length+i);
                for(int i=0;i<after.Length;i++)Set(after[i],band.Key.Queue+1+i);
            }
            ApplyKnown();
        }
        List<Row> BuildRows()
        {
            var rows=new List<Row>();long rank=0;
            foreach(var owner in owners.OrderBy(o=>o.Arrival))
            {
                if(!owner.Compatible)continue;
                var roots=new List<(float Local,long Arrival,Invocation Invocation,Node Node)>();
                foreach(var invocation in invocations.Where(i=>ReferenceEquals(i.Owner,owner)))
                {
                    if(invocation.Global.HasValue){owner.Warn("Invocation globalZ propagation is unverified; retaining the existing external source band.");continue;}
                    if(invocation.Local.HasValue)roots.Add((invocation.Local.Value,invocation.Arrival,invocation,null));
                    else foreach(var node in invocation.Nodes.Where(n=>n.Parent==null))roots.Add((node.Local,node.Arrival,null,node));
                }
                foreach(var root in roots.OrderBy(r=>r.Local).ThenBy(r=>r.Arrival))
                    if(root.Node!=null)Visit(root.Node,root.Local<0,rows,ref rank);
                    else foreach(var node in Ordered(root.Invocation.Nodes.Where(n=>n.Parent==null)))Visit(node,root.Local<0,rows,ref rank);
            }
            // This adapter deliberately does not relocate explicit-global commands across
            // incompatible old screen/actor bands without original constructor evidence.
            var globals=rows.Where(r=>r.Global!=0).ToArray();
            foreach(var row in globals)
                if(globals.Any(other=>other.Entry.Legacy.Relative!=row.Entry.Legacy.Relative&&
                    !other.Band.Equals(row.Band)))
                {
                    row.Entry.Node.Invocation.Owner.Warn("Mixed screen/actor globalZ call domains have unverified external mapping; retaining their legacy bands.");
                    rows.Remove(row);
                }
            return rows;
        }
        void Visit(Node node,bool before,List<Row> rows,ref long rank)
        {
            foreach(var child in Ordered(node.Children.Where(n=>n.Local<0)))Visit(child,before,rows,ref rank);
            long current=rank++;
            bool unsupported=false;
            for(var parent=node.Parent;parent!=null;parent=parent.Parent)
                if(parent.Global.HasValue&&parent.Global.Value!=0&&!node.Global.HasValue)unsupported=true;
            if(unsupported)node.Invocation.Owner.Warn("Implicit globalZ inheritance through a source attachment is unverified; retaining legacy state.");
            else foreach(var entry in entries.Where(e=>ReferenceEquals(e.Node,node)&&!e.Dormant))
            {
                bool global=node.Global.HasValue&&node.Global.Value!=0;
                // External callbacks have no independently proven plane identity. Fail the external projection atomically within this domain.
                if(entry.ExternalPlane!=null&&entries.Any(e=>e.ExternalRejected))continue;
                rows.Add(new Row{Entry=entry,Band=global?(entry.ExternalAnchor??entry.Legacy.Resolve(node.Invocation.Owner.Anchor)):node.Invocation.Owner.Anchor,
                    Before=global?node.Global.Value<0:before,Global=global?node.Global.Value:0,Rank=current});
            }
            foreach(var child in Ordered(node.Children.Where(n=>n.Local>=0)))Visit(child,before,rows,ref rank);
        }
        static IOrderedEnumerable<Node> Ordered(IEnumerable<Node> nodes)=>nodes.OrderBy(n=>n.Local).ThenBy(n=>n.Index).ThenBy(n=>n.Arrival);
        void Set(Row row,int queue){row.Entry.Target=row.Band;row.Entry.Queue=queue;}
        void ApplyKnown()
        {
            foreach(var entry in entries)
            {
                if(entry.Queue==0||!entry.Renderer||ReferenceEquals(entry.Renderer,entry.Node.Invocation.Owner.Body))continue;
                if(entry.Renderer.sortingLayerID!=entry.Target.Layer)entry.Renderer.sortingLayerID=entry.Target.Layer;
                if(entry.Renderer.sortingOrder!=entry.Target.Order)entry.Renderer.sortingOrder=entry.Target.Order;
                foreach(var material in entry.Materials)if(material&&entry.Owns(material)&&!Persistent(material)&&!BodyMaterial(material)&&originals[material].Claims.Count==1)
                    if(material.renderQueue!=entry.Queue)material.renderQueue=entry.Queue;
            }
        }
        void Restore(Entry entry)
        {
            // Cleanup can occur before the next frame refresh. Re-observe borrowed
            // bodies before restoring any formerly owned material's queue.
            foreach(var owner in owners.ToArray())owner.Refresh();
            var legacy=entry.Legacy.Resolve(entry.Node.Invocation.Owner.Anchor);
            if(entry.Renderer&&!entry.Dormant&&!ReferenceEquals(entry.Renderer,entry.Node.Invocation.Owner.Body))
            {
                if(entry.Renderer.sortingLayerID!=legacy.Layer)entry.Renderer.sortingLayerID=legacy.Layer;
                if(entry.Renderer.sortingOrder!=legacy.Order)entry.Renderer.sortingOrder=legacy.Order;
            }
            foreach(var material in entry.Materials)if(material&&entry.Owns(material)&&!Persistent(material)&&!BodyMaterial(material)&&originals.TryGetValue(material,out var state))material.renderQueue=state.Queue;
        }
        void Release(Entry entry)
        {
            if(!entries.Remove(entry))return;Restore(entry);
            foreach(var material in entry.Materials)if(originals.TryGetValue(material,out var state))
            {state.Claims.Remove(entry);if(state.Claims.Count==0)originals.Remove(material);}
            entry.Materials.Clear();dirty=true;
        }
        public void Dispose()
        {
            if(disposed)return;
            foreach(var invocation in invocations.ToArray())invocation.Dispose();
            foreach(var entry in entries.ToArray())Release(entry);
            owners.Clear();originals.Clear();disposed=true;
        }
        static bool Persistent(Material material)
        {
#if UNITY_EDITOR
            return material&&UnityEditor.EditorUtility.IsPersistent(material);
#else
            return false;
#endif
        }
        static void Finite(float? value){if(value.HasValue&&!float.IsFinite(value.Value))throw new ArgumentOutOfRangeException(nameof(value));}
        bool BodyMaterial(Material material)=>owners.Any(owner=>owner.BodyMaterials.Contains(material));
        void Check(){if(disposed)throw new ObjectDisposedException(nameof(SourceLayerOrder));}
    }
}
