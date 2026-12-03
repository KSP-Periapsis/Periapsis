// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;

namespace Contracts
{
    /// <summary>
    /// Plan 1644: what an accepted contract does in the contract system. Accepting registers its parameters (a parameter subscribes to the game's events in
    /// its register hook: Contract Configurator's and SCANsat's do [P: the modding reference's lifecycle]), the system updates every active contract each
    /// frame, a parameter's change of state reaches its parent and the contract, and active contracts are saved and loaded with their parameter trees.
    /// </summary>
    public partial class Contract
    {
        /// <summary>Registers the parameter tree once (each parameter's register hook).</summary>
        public void PeriapsisRegisterParameters()
        {
            foreach (var p in _parameters.ToArray())
                p.PeriapsisRegister();
        }

        /// <summary>The contract's update hook and its enabled parameters' (the system's frame for an active contract).</summary>
        public void PeriapsisUpdate()
        {
            OnUpdate();
            foreach (var p in _parameters.ToArray())
                p.PeriapsisUpdate();
        }

        /// <summary>The whole contract as a <c>CONTRACT</c> node: its class, its own save, then one <c>PARAM</c> node per top-level parameter.</summary>
        public ConfigNode PeriapsisSaveNode()
        {
            var node = new ConfigNode("CONTRACT");
            node.AddValue("type", GetType().Name);
            node.AddValue("prestige", ((int)prestige).ToString(System.Globalization.CultureInfo.InvariantCulture));
            node.AddValue("seed", MissionSeed.ToString(System.Globalization.CultureInfo.InvariantCulture));
            node.AddValue("dateAccepted", dateAccepted);
            if (agent != null)
                node.AddValue("agent", agent.PeriapsisConfigName ?? agent.Name);
            foreach (var p in _parameters)
                node.AddNode(p.PeriapsisSaveNode());
            Save(node);
            return node;
        }

        /// <summary>
        /// A contract back from its <c>CONTRACT</c> node (<paramref name="typeOf"/> finds a class by name in the loaded mods): the parameters first, then the
        /// contract's own load hook [H: that order]. Null when its class is not loaded.
        /// </summary>
        public static Contract PeriapsisLoadNode(ConfigNode node, Func<string, Type> typeOf)
        {
            var type = typeOf(node.GetValue("type") ?? "");
            if (type == null || !typeof(Contract).IsAssignableFrom(type))
                return null;
            var c = (Contract)Activator.CreateInstance(type);
            if (int.TryParse(node.GetValue("prestige"), out var pr))
                c.prestige = (ContractPrestige)pr;
            if (int.TryParse(node.GetValue("seed"), out var seed))
                c.MissionSeed = seed;
            if (double.TryParse(node.GetValue("dateAccepted"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var da))
                c.dateAccepted = da;
            if (node.GetValue("agent") is { } a)
                c.agent = Agents.AgentList.Instance.GetAgent(a);
            foreach (var pn in node.GetNodes("PARAM"))
                if (ContractParameter.PeriapsisLoadNode(pn, typeOf) is { } p)
                {
                    p.ID = pn.GetValue("id");
                    p.Attach(c, c);
                    p.PeriapsisSetRoot(c);
                    c._parameters.Add(p);
                }
            return Load(c, node);
        }
    }

    public partial class ContractParameter
    {
        private bool _registered;

        /// <summary>The register hook, once, then the children's.</summary>
        public void PeriapsisRegister()
        {
            if (!_registered)
            {
                _registered = true;
                OnRegister();
            }
            foreach (var p in _children.ToArray())
                p.PeriapsisRegister();
        }

        /// <summary>The update hook of an enabled parameter, then its children's.</summary>
        public void PeriapsisUpdate()
        {
            if (!enabled)
                return;
            OnUpdate();
            foreach (var p in _children.ToArray())
                p.PeriapsisUpdate();
        }

        /// <summary>A change of state: its listeners, the game's parameter event, then its parent (the contract completes when every required one is).</summary>
        private void PeriapsisSetState(ParameterState s)
        {
            if (state == s)
                return;
            state = s;
            OnStateChange.Fire(this, s);
            if (Root != null)
                GameEvents.Contract.onParameterChange.Fire(Root, this);
            Parent?.ParameterStateUpdate(this);
        }

        /// <summary>The parameter as a <c>PARAM</c> node: its class, id, state and enabled flag, its own save, then its children.</summary>
        public ConfigNode PeriapsisSaveNode()
        {
            var node = new ConfigNode("PARAM");
            node.AddValue("name", GetType().Name);
            if (ID != null)
                node.AddValue("id", ID);
            node.AddValue("state", state.ToString());
            node.AddValue("enabled", enabled);
            node.AddValue("optional", optional);
            OnSave(node);
            foreach (var p in _children)
                node.AddNode(p.PeriapsisSaveNode());
            return node;
        }

        /// <summary>A parameter back from its <c>PARAM</c> node (children first, then its load hook); null when its class is not loaded.</summary>
        public static ContractParameter PeriapsisLoadNode(ConfigNode node, Func<string, Type> typeOf)
        {
            var type = typeOf(node.GetValue("name") ?? "");
            if (type == null || !typeof(ContractParameter).IsAssignableFrom(type) || type.GetConstructor(Type.EmptyTypes) == null)
                return null;
            var p = (ContractParameter)Activator.CreateInstance(type);
            if (Enum.TryParse<ParameterState>(node.GetValue("state"), out var s))
                p.state = s;
            if (bool.TryParse(node.GetValue("enabled"), out var en))
                p.enabled = en;
            if (bool.TryParse(node.GetValue("optional"), out var op))
                p.optional = op;
            p.OnLoad(node);
            foreach (var cn in node.GetNodes("PARAM"))
                if (PeriapsisLoadNode(cn, typeOf) is { } child)
                {
                    child.ID = cn.GetValue("id");
                    p._children.Add(child);
                }
            foreach (var child in p._children)
                child.Attach(null, p);
            return p;
        }

        /// <summary>Sets the root of a loaded tree (after the contract holds it).</summary>
        internal void PeriapsisSetRoot(Contract root)
        {
            Attach(root, Parent);
            foreach (var c in _children)
                c.PeriapsisSetRoot(root);
        }
    }

    public partial class ContractSystem
    {
        /// <summary>One frame of the contract system: every active contract's update.</summary>
        public void PeriapsisUpdateActive(Action<Action> guard)
        {
            foreach (var c in Contracts.ToArray())
                if (c.ContractState == Contract.State.Active)
                    guard(c.PeriapsisUpdate);
        }
    }
}
