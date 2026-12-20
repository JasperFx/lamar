using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using JasperFx.CodeGeneration;
using JasperFx.CodeGeneration.Expressions;
using JasperFx.CodeGeneration.Frames;
using JasperFx.CodeGeneration.Model;
using JasperFx.Core.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace Lamar.IoC.Instances;

public class FuncResolverDefinition : IGeneratedType, IGeneratedMethod
{
    private readonly FramesCollection _frames;
    private readonly GenerationRules _rules;
    private readonly Scope _scope;
    private readonly Argument _scopeArgument;
    private readonly GeneratedInstance _instance;

    public FuncResolverDefinition(GeneratedInstance instance, Scope scope, GenerationRules rules = null)
    {
        _instance = instance;
        _scope = scope;
        _rules = rules ?? new GenerationRules("Jasper.Generated");
        _scopeArgument = new Argument(typeof(Scope), "scope");
        var frame = instance.CreateBuildFrame();

        _frames = new FramesCollection(null) { frame };
    }

    FramesCollection IGeneratedMethod.Frames => _frames;
    public Argument[] Arguments => new[] { _scopeArgument };
    IList<Variable> IGeneratedMethod.DerivedVariables { get; } = new List<Variable>();
    IList<IVariableSource> IGeneratedMethod.Sources { get; } = new List<IVariableSource>();
    public string MethodName => "Resolve";

    IList<Setter> IGeneratedType.Setters { get; } = new List<Setter>();
    IList<InjectedField> IGeneratedType.AllInjectedFields { get; } = new List<InjectedField>();
    GenerationRules IGeneratedType.Rules => _rules;
    public string TypeName => "FuncResolverDefinition";

    public Func<Scope, object> BuildResolver()
    {
        var arranger = new MethodFrameArranger(this, this);
        arranger.Arrange(out var mode, out var top);

        var definition = new LambdaDefinition
        {
            Context = _scope
        };
        var scope = definition.RegisterExpression(_scopeArgument).As<ParameterExpression>();
        definition.Arguments = new[] { scope };

        if (top is not IResolverFrame)
        {
            throw new InvalidOperationException($"Frame type {top} does not implement {nameof(IResolverFrame)}");
        }

        var frames = orderByDependencies(top);
        createSingletonDependenciesInOrder();

        foreach (var frame in frames)
        {
            frame.As<IResolverFrame>().WriteExpressions(definition);
        }

        return definition.Compile<Func<Scope, object>>();
    }

    // Objects should be created depth first in constructor parameter order, as MS DI does, so that
    // disposing them in reverse order of creation disposes a consumer before its dependencies. The
    // frame arranger keeps a valid dependency order, but not that one for independent frames, so walk
    // the frames from the last one (the service being built) through the variables each one uses
    // The frames keep their Next links, so a frame still knows whether it is the last one (which returns
    // the service). Only the order the expressions are written in changes, and the last frame stays last
    private static IReadOnlyList<Frame> orderByDependencies(Frame top)
    {
        var frames = new List<Frame>();
        for (var frame = top; frame != null; frame = frame.Next) frames.Add(frame);

        if (frames.Count < 3)
        {
            return frames;
        }

        var ordered = new List<Frame>(frames.Count);

        void visit(Frame frame)
        {
            if (ordered.Contains(frame) || !frames.Contains(frame))
            {
                return;
            }

            foreach (var variable in frame.Uses)
            {
                if (variable.Creator != null && !ReferenceEquals(variable.Creator, frame))
                {
                    visit(variable.Creator);
                }
            }

            ordered.Add(frame);
        }

        visit(frames[frames.Count - 1]);

        // Anything not reachable from the last frame keeps the arranger's order
        return ordered.Count == frames.Count ? ordered : frames;
    }

    // Singleton dependencies are injected into the compiled resolver as constants, so they are created
    // while it is built rather than when it runs. Create them depth first in constructor parameter order
    // so that their creation order (and so their disposal order) matches MS DI
    private void createSingletonDependenciesInOrder()
    {
        var root = _scope.Root ?? _scope;
        var visited = new HashSet<Instance>();

        void visit(Instance instance)
        {
            if (instance?.ImmediateDependencies == null)
            {
                return;
            }

            foreach (var dependency in instance.ImmediateDependencies)
            {
                if (dependency == null || !visited.Add(dependency))
                {
                    continue;
                }

                if (dependency.Lifetime == ServiceLifetime.Singleton)
                {
                    if (dependency.PlanningSucceeded && !dependency.IsInlineDependency())
                    {
                        dependency.QuickResolve(root);
                    }

                    continue;
                }

                visit(dependency);
            }
        }

        visit(_instance);
    }
}