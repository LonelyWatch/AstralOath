using System;
using System.Collections.Generic;

namespace AstralOath.Client.Common
{
    public static class FormationSelection
    {
        // Public positions are one-based. Front/right=1, lower=2, upper=3, back/left=4.
        public static string[] Assign(IReadOnlyList<string> slots,int position,string instanceId,Func<string,string> templateFor)
        {
            if(slots==null||slots.Count>4||position<1||position>4||templateFor==null)
                throw new ArgumentException("A formation has four ordered positions.");
            var next=new string[4];for(int i=0;i<4;i++)next[i]=i<slots.Count?slots[i]??"":"";
            if(!string.IsNullOrEmpty(instanceId))
            {
                string template=templateFor(instanceId);
                if(string.IsNullOrEmpty(template))throw new ArgumentException("The chosen hero must be owned.",nameof(instanceId));
                for(int i=0;i<4;i++)if(!string.IsNullOrEmpty(next[i])&&templateFor(next[i])==template)next[i]="";
            }
            next[position-1]=instanceId??"";
            return next;
        }
    }
}
