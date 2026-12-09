namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-68 (P-9, review): nothing runs inside the demo's Keycloak container (1 GiB, about 950 MiB in use: a kcadm JVM there restarted it
/// in DEMO-PAY and gave no output in PLAN-65). kcadm runs in a one-off container of Keycloak's own image that shares its network
/// (localhost:8080 is Keycloak) and has its own memory; a value of Keycloak's environment is read with <c>docker inspect</c> on the host,
/// into a shell variable, never printed and never on a command line (the admin password reaches kcadm's prompt on stdin).
/// </summary>
internal static class VpsKeycloakAdmin
{
    /// <summary>A shell expression that prints one variable of the container's environment (the container in <paramref name="container"/>).</summary>
    public static string EnvValue(string container, string name) =>
        $"$(docker inspect -f '{{{{range .Config.Env}}}}{{{{println .}}}}{{{{end}}}}' {container} | sed -n 's/^{name}=//p')";

    /// <summary>
    /// Shell lines that run <c>kcadm.sh <paramref name="kcadmArgs"/></c> in a sibling container of the Keycloak container named by the
    /// shell variable <c>$kc</c>, signed in to the master realm. <paramref name="kcadmArgs"/> carries no single quote.
    /// </summary>
    public static string Script(string kcadmArgs)
    {
        if (kcadmArgs.Contains('\'', StringComparison.Ordinal))
            throw new ArgumentException("kcadm arguments with a single quote are not supported", nameof(kcadmArgs));
        return
            "KEYCLOAK_ADMIN=" + EnvValue("\"$kc\"", "KEYCLOAK_ADMIN") + " KEYCLOAK_ADMIN_PASSWORD=" + EnvValue("\"$kc\"", "KEYCLOAK_ADMIN_PASSWORD") + " \\\n" +
            "  docker run --rm -i --memory 512m --network \"container:$kc\" -e KEYCLOAK_ADMIN -e KEYCLOAK_ADMIN_PASSWORD \\\n" +
            "    --entrypoint sh \"$(docker inspect -f '{{.Config.Image}}' \"$kc\")\" -c '{ printf \"%s\\n\" \"$KEYCLOAK_ADMIN_PASSWORD\"; sleep 2; } | " +
            "timeout 60 /opt/keycloak/bin/kcadm.sh config credentials --config /tmp/kcadm.config --server http://localhost:8080 --realm master " +
            "--user \"$KEYCLOAK_ADMIN\" > /dev/null 2>&1 && /opt/keycloak/bin/kcadm.sh " + kcadmArgs + " --config /tmp/kcadm.config' < /dev/null\n";
    }
}
