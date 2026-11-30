// Each case opens its own browser context on the one browser DemoSite starts, so cases share
// nothing but the read-only published demo. Four workers is the fastest stable count measured on
// a 16-core machine (issue #839) and fits the 4-core release runner. Override it with MSTest's own
// settings, e.g. --settings with <MSTest><Parallelize><Workers>2</Workers></Parallelize></MSTest>.
[assembly: Parallelize(Workers = 4, Scope = ExecutionScope.MethodLevel)]
