# StatisticCore for COBOL

COBOL uses named CALLs with numeric data items. For example, `CALL "STAT-DATA-CREATE" RETURNING DATA-HANDLE`, then `CALL "STAT-DATA-ADD" USING DATA-HANDLE OBSERVATION RETURNING OK`. Append each observation individually; this common dataset-handle API avoids requiring COBOL table arguments. `CALL "STAT-DATA-DESTROY" USING DATA-HANDLE` releases the dataset.

The `STAT-MEAN`, `STAT-MEDIAN`, `STAT-MODE`, `STAT-TRIMMED-MEAN`, `STAT-VARIANCE`, `STAT-STD-DEV`, `STAT-QUANTILE`, `STAT-PERCENTILE`, `STAT-IQR`, `STAT-SKEWNESS`, and `STAT-KURTOSIS` names provide univariate summaries. Every call with a value uses `RETURNING` into a numeric data item. Variance/std-dev take 0 for population or 1 for sample; quantile q is in [0,1], percentile p in [0,100].

Paired datasets are used by covariance, correlation, regression, polynomial/curve fitting, interpolation, t-tests, and chi-square tests. Regression and test results are returned in the `STAT-REGRESSION-*`, `STAT-T-TEST-P-VALUE`, and `STAT-CHI-SQUARE-P-VALUE` accessors. `STAT-CURVE-FIT` takes a quoted expression, x/y handles, and parameter count; retrieve parameters using `STAT-CURVE-PARAMETER`. The expression grammar and function definitions are in the Pascal manual.

`STAT-PDF`, `STAT-CDF`, and `STAT-PPF` take a distribution code (`STAT-NORMAL`, `STAT-BINOMIAL`, or `STAT-POISSON`), value/probability, and two numeric parameters. `STAT-SAMPLE` and `STAT-MOVING-AVERAGE` return dataset handles. `STAT-QUADRATIC` returns 0, 1, or 2 real roots; `STAT-QUADRATIC-ROOT` retrieves a root by zero-based index. Counts/capacities and invalid-result behavior are documented in the Pascal manual.
