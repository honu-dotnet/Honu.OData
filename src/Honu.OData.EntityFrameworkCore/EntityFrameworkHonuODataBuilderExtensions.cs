using System.Reflection;
using Honu.OData.EntityFrameworkCore;
using Honu.OData.Hosting;
using Microsoft.EntityFrameworkCore;

// ReSharper disable once CheckNamespace
namespace Microsoft.Extensions.DependencyInjection;

public static class EntityFrameworkHonuODataBuilderExtensions
{
    /// <summary>
    /// Adds an Entity Framework Core OData service with its own EDM model (from <typeparamref name="TContext"/>)
    /// and route prefix.
    /// </summary>
    /// <typeparam name="TContext">
    /// The DbContext. Needs a constructor accepting <c>DbContextOptions&lt;TContext&gt;</c>.
    /// </typeparam>
    /// <param name="builder">
    /// The Honu OData builder.
    /// </param>
    /// <param name="name">
    /// Unique service name; default route prefix and EDM namespace.
    /// </param>
    /// <param name="configureDbContext">
    /// DbContext configuration (provider, connection string). It is used to build the EDM model at startup and,
    /// unless <see cref="EntityFrameworkODataServiceOptions.RegisterDbContext"/> is false, for <c>AddDbContext</c>.
    /// </param>
    /// <param name="configure">
    /// Service configuration.
    /// </param>
    public static HonuODataBuilder AddEntityFrameworkService<TContext>(
        this HonuODataBuilder builder,
        string name,
        Action<DbContextOptionsBuilder> configureDbContext,
        Action<EntityFrameworkODataServiceOptions>? configure = null)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(configureDbContext);

        var options = new EntityFrameworkODataServiceOptions(name, typeof(TContext));
        configure?.Invoke(options);

        // design time instance, only to read the model (no connection is opened)
        var contextOptions = new DbContextOptionsBuilder<TContext>();
        configureDbContext(contextOptions);

        using var emptyServices = new ServiceCollection().BuildServiceProvider();
        using var context = ActivatorUtilities.CreateInstance<TContext>(emptyServices, contextOptions.Options);
        var efModel = context.Model;

        Action<IServiceCollection>? register = options.RegisterDbContext
            ? services => services.AddDbContext<TContext>(configureDbContext)
            : null;

        return builder.AddService(new EntityFrameworkODataService(options, efModel, register));
    }

    /// <summary>
    /// Non-generic <see cref="AddEntityFrameworkService{TContext}"/>, for a DbContext found at runtime
    /// (e.g. generated code, see <see cref="FindDbContextType"/>).
    /// </summary>
    public static HonuODataBuilder AddEntityFrameworkService(
        this HonuODataBuilder builder,
        Type contextType,
        string name,
        Action<DbContextOptionsBuilder> configureDbContext,
        Action<EntityFrameworkODataServiceOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(contextType);
        if (!typeof(DbContext).IsAssignableFrom(contextType) || contextType.IsAbstract)
        {
            throw new ArgumentException($"{contextType.FullName} is not a non-abstract DbContext.", nameof(contextType));
        }

        var generic = typeof(EntityFrameworkHonuODataBuilderExtensions)
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == nameof(AddEntityFrameworkService) && m.IsGenericMethodDefinition)
            .MakeGenericMethod(contextType);

        try
        {
            return (HonuODataBuilder)generic.Invoke(null, new object?[] { builder, name, configureDbContext, configure })!;
        }
        catch (TargetInvocationException e) when (e.InnerException != null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
            throw;
        }
    }

    /// <summary>
    /// The single public non-abstract DbContext in a namespace (and its sub-namespaces) of the assembly,
    /// or null when there is none. Throws when there are several.
    /// </summary>
    public static Type? FindDbContextType(Assembly assembly, string @namespace)
    {
        var contexts = assembly.GetExportedTypes()
            .Where(t => t.IsClass && !t.IsAbstract && typeof(DbContext).IsAssignableFrom(t))
            .Where(t => t.Namespace == @namespace || t.Namespace?.StartsWith(@namespace + ".") == true)
            .ToArray();

        return contexts.Length switch
        {
            0 => null,
            1 => contexts[0],
            _ => throw new InvalidOperationException(
                $"Namespace {@namespace} contains several DbContexts: {string.Join(", ", contexts.Select(c => c.Name))}."),
        };
    }
}
