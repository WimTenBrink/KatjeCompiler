# StatisticCore for BASIC

Use `STAT_DATA_CREATE()` for a dataset handle, `STAT_DATA_ADD(handle,value)` to append values, and `STAT_DATA_DESTROY(handle)` when done. A dataset can hold up to 8192 numeric values; up to 16 datasets may be active. This handle-based API is shared with Pascal and COBOL.

The summaries are `STAT_MEAN`, `STAT_MEDIAN`, `STAT_MODE`, `STAT_TRIMMED_MEAN`, `STAT_VARIANCE`, `STAT_STD_DEV`, `STAT_QUANTILE`, `STAT_PERCENTILE`, `STAT_IQR`, `STAT_SKEWNESS`, and `STAT_KURTOSIS`. Variance/std-dev take 0 for population or 1 for sample; quantile uses q in [0,1], percentile p in [0,100].

For paired equal-length datasets use `STAT_COVARIANCE`, `STAT_PEARSON`, `STAT_SPEARMAN`, `STAT_LINEAR_REGRESSION`, `STAT_POLY_FIT`, `STAT_CURVE_FIT`, and `STAT_INTERPOLATE`. Fit results are read through the documented accessor functions. Curve-fit expressions accept X and A..H with arithmetic and EXP/LOG/LN/SIN/COS/SQRT/ABS. Interpolation mode 0 is linear and 1 is a natural cubic spline; x values must be strictly increasing.

`STAT_T_TEST` is Welch's two-sample test; `STAT_CHI_SQUARE_TEST` compares paired observed and expected counts. `STAT_PDF`, `STAT_CDF`, and `STAT_PPF` support `STAT_NORMAL`, `STAT_BINOMIAL`, and `STAT_POISSON`. `STAT_SAMPLE` and `STAT_MOVING_AVERAGE` return new dataset handles. `STAT_AUTOCORRELATION` accepts a lag. `STAT_QUADRATIC(a,b,c)` returns the number of real roots; use `STAT_QUADRATIC_ROOT(index)` to retrieve the ascending roots.

Paired operations require equal nonempty lengths. Invalid numeric results are NaN; status functions return zero on failure. Sampling uses a deterministic internal generator; dataset capacity and degree limits are described in the Pascal manual.
