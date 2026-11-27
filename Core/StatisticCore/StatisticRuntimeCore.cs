namespace RuntimeCore.Statistic;

public sealed class StatisticRuntimeCore : IRuntimeCore
{
    private static readonly string[] Functions = [
        "rb_stat_data_create", "rb_stat_data_add", "rb_stat_data_count", "rb_stat_data_get", "rb_stat_data_clear", "rb_stat_data_destroy",
        "rb_stat_mean", "rb_stat_median", "rb_stat_mode", "rb_stat_trimmed_mean", "rb_stat_variance", "rb_stat_std_dev",
        "rb_stat_quantile", "rb_stat_percentile", "rb_stat_iqr", "rb_stat_skewness", "rb_stat_kurtosis",
        "rb_stat_covariance", "rb_stat_pearson", "rb_stat_spearman", "rb_stat_linear_regression", "rb_stat_regression_slope",
        "rb_stat_regression_intercept", "rb_stat_regression_r_squared", "rb_stat_poly_fit", "rb_stat_poly_coefficient",
        "rb_stat_curve_fit", "rb_stat_curve_parameter", "rb_stat_interpolate", "rb_stat_t_test", "rb_stat_t_test_p_value",
        "rb_stat_chi_square_test", "rb_stat_chi_square_p_value", "rb_stat_pdf", "rb_stat_cdf", "rb_stat_ppf",
        "rb_stat_sample", "rb_stat_moving_average", "rb_stat_autocorrelation", "rb_stat_quadratic", "rb_stat_quadratic_root"
    ];

    public IReadOnlyDictionary<string, Func<RuntimeLanguageBinding>> LanguageBindings { get; } =
        new Dictionary<string, Func<RuntimeLanguageBinding>>(StringComparer.OrdinalIgnoreCase)
        {
            ["basic"] = DefineBasicBindings, ["pascal"] = DefinePascalBindings, ["cobol"] = DefineCobolBindings, ["c"] = DefineCBindings
        };

    public RuntimeCoreDefinition Definition { get; } = new(
        "statistic", "Statistic", "Descriptive and inferential statistics, fitting, interpolation, sampling, probability distributions, and quadratic roots.", [], Functions,
        SupportedLanguageIds: ["basic", "pascal", "cobol", "c"]);

    private static RuntimeLanguageBinding DefineBasicBindings() => CreateBinding("basic", "Double", "STAT_", "STAT_");
    private static RuntimeLanguageBinding DefinePascalBindings() => CreateBinding("pascal", "Double", "Stat", "STAT_");
    private static RuntimeLanguageBinding DefineCobolBindings() => CreateBinding("cobol", "double", "STAT-", "STAT-");
    private static RuntimeLanguageBinding DefineCBindings() => CreateBinding("c", "double", "rb_stat_", "STAT_");

    private static RuntimeLanguageBinding CreateBinding(string language, string number, string prefix, string constantPrefix)
    {
        string[] names = [
            "DATA_CREATE", "DATA_ADD", "DATA_COUNT", "DATA_GET", "DATA_CLEAR", "DATA_DESTROY", "MEAN", "MEDIAN", "MODE", "TRIMMED_MEAN",
            "VARIANCE", "STD_DEV", "QUANTILE", "PERCENTILE", "IQR", "SKEWNESS", "KURTOSIS", "COVARIANCE", "PEARSON", "SPEARMAN",
            "LINEAR_REGRESSION", "REGRESSION_SLOPE", "REGRESSION_INTERCEPT", "REGRESSION_R_SQUARED", "POLY_FIT", "POLY_COEFFICIENT",
            "CURVE_FIT", "CURVE_PARAMETER", "INTERPOLATE", "T_TEST", "T_TEST_P_VALUE", "CHI_SQUARE_TEST", "CHI_SQUARE_P_VALUE",
            "PDF", "CDF", "PPF", "SAMPLE", "MOVING_AVERAGE", "AUTOCORRELATION", "QUADRATIC", "QUADRATIC_ROOT"
        ];
        string Alias(string name) => language switch
        {
            "basic" => prefix + name,
            "pascal" => prefix + string.Concat(name.Split('_').Select(part => char.ToUpperInvariant(part[0]) + part[1..].ToLowerInvariant())),
            "cobol" => prefix + name.Replace('_', '-'),
            _ => "rb_stat_" + name.ToLowerInvariant()
        };
        string textType = language == "c" ? "const char *" : "String";
        RuntimeLanguageMember F(int index, int arity, string description, string? returnType = null) => new(
            RuntimeLanguageMemberKind.Function, Alias(names[index]), Enumerable.Range(0, arity)
                .Select(i => new RuntimeLanguageParameter($"arg{i + 1}", index == 26 && i == 0 ? textType : number)).ToArray(), returnType ?? number, description, Functions[index]);
        var members = new List<RuntimeLanguageMember>
        {
            F(0,0,"Create an empty dataset and return its handle; returns zero if the bounded table is full.","Integer"),
            F(1,2,"Append a number to a dataset; returns one on success."), F(2,1,"Return the number of values in a dataset.","Integer"),
            F(3,2,"Read a zero-based value by index."), F(4,1,"Remove all values from a dataset."), F(5,1,"Release a dataset handle."),
            F(6,1,"Arithmetic mean."),F(7,1,"Median."),F(8,1,"Mode; ties select the smallest value."),F(9,2,"Trimmed mean; proportion must be from 0 inclusive to 0.5 exclusive."),
            F(10,2,"Variance with second argument 0 for population or 1 for sample."),F(11,2,"Standard deviation with second argument 0 for population or 1 for sample."),
            F(12,2,"Quantile using the inclusive linear-interpolation method; q is in [0,1]."),F(13,2,"Percentile using p in [0,100]."),F(14,1,"Interquartile range Q3-Q1."),
            F(15,1,"Adjusted sample skewness."),F(16,1,"Adjusted excess sample kurtosis."),F(17,3,"Covariance; third argument 0 for population or 1 for sample."),
            F(18,2,"Pearson correlation of equal-length datasets."),F(19,2,"Spearman rank correlation; ties use average ranks."),
            F(20,2,"Fit y=m*x+b; returns one on success."),F(21,0,"Slope from the most recent successful linear fit."),F(22,0,"Intercept from the most recent successful linear fit."),F(23,0,"R-squared from the most recent successful linear fit."),
            F(24,3,"Fit a polynomial of degree 0..8; x/y datasets must have enough points."),F(25,1,"Read coefficient by ascending power after PolyFit."),
            F(26,4,"Levenberg-Marquardt fit using expression variables X and A..H; expression supports arithmetic, ^, exp/log/sin/cos/sqrt/abs."),F(27,1,"Read fitted parameter A..H by zero-based index."),
            F(28,4,"Interpolate paired x/y datasets at x; mode 0 linear, mode 1 natural cubic spline."),F(29,2,"Welch two-sample t statistic."),F(30,0,"Two-sided p-value from the most recent successful t-test."),
            F(31,2,"Pearson chi-square statistic for observed/expected datasets."),F(32,0,"Upper-tail p-value from the most recent successful chi-square test."),
            F(33,3,"PDF/PMF: distribution, x, parameter1, parameter2. Normal(mu,sigma), Binomial(n,p), Poisson(lambda)."),
            F(34,3,"CDF: distribution, x, parameter1, parameter2."),F(35,3,"PPF: distribution, probability, parameter1, parameter2."),
            F(36,3,"Draw n values with or without replacement; returns a new dataset handle."),F(37,2,"Create a moving-average dataset with the specified window."),
            F(38,2,"Autocorrelation at a nonnegative lag."),F(39,3,"Solve a*x^2+b*x+c=0; returns 0, 1, or 2 real roots."),F(40,1,"Read a real root by zero-based index after Quadratic.")
        };
        members.AddRange([
            new(RuntimeLanguageMemberKind.Constant, constantPrefix + "NORMAL", [], language == "c" ? "int" : "Integer", "Normal distribution code (1)."),
            new(RuntimeLanguageMemberKind.Constant, constantPrefix + "BINOMIAL", [], language == "c" ? "int" : "Integer", "Binomial distribution code (2)."),
            new(RuntimeLanguageMemberKind.Constant, constantPrefix + "POISSON", [], language == "c" ? "int" : "Integer", "Poisson distribution code (3).")
        ]);
        return new RuntimeLanguageBinding(language, [], members);
    }

    public string GetSourceTemplate(RuntimeCoreContext context) => """
        #include <ctype.h>
        #include <math.h>
        #include <stdint.h>
        #include <stdlib.h>
        #include <limits.h>
        #include <string.h>
        #define RB_STAT_DATASETS 16
        #define RB_STAT_CAPACITY 8192
        #define RB_STAT_MAX_PARAMETERS 8
        #define STAT_NORMAL 1
        #define STAT_BINOMIAL 2
        #define STAT_POISSON 3
        typedef struct { int active; int count; double values[RB_STAT_CAPACITY]; } rb_stat_dataset;
        static rb_stat_dataset rb_stat_data[RB_STAT_DATASETS];
        static double rb_stat_result_slope, rb_stat_result_intercept, rb_stat_result_r2, rb_stat_result_p;
        static double rb_stat_poly[9], rb_stat_curve[RB_STAT_MAX_PARAMETERS];
        static int rb_stat_poly_degree, rb_stat_curve_count, rb_stat_quadratic_count;
        static double rb_stat_roots[2];
        static uint64_t rb_stat_rng = UINT64_C(0x9e3779b97f4a7c15);
        static int rb_stat_valid(int h) { return h >= 1 && h <= RB_STAT_DATASETS && rb_stat_data[h-1].active; }
        static int rb_stat_data_create(void) { for (int i=0;i<RB_STAT_DATASETS;i++) if (!rb_stat_data[i].active) { rb_stat_data[i].active=1; rb_stat_data[i].count=0; return i+1; } return 0; }
        static int rb_stat_data_add(int h,double v) { if (!rb_stat_valid(h)||!isfinite(v)||rb_stat_data[h-1].count>=RB_STAT_CAPACITY) return 0; rb_stat_data[h-1].values[rb_stat_data[h-1].count++]=v; return 1; }
        static int rb_stat_data_count(int h) { return rb_stat_valid(h)?rb_stat_data[h-1].count:0; }
        static double rb_stat_data_get(int h,int i) { return rb_stat_valid(h)&&i>=0&&i<rb_stat_data[h-1].count?rb_stat_data[h-1].values[i]:NAN; }
        static int rb_stat_data_clear(int h) { if(!rb_stat_valid(h))return 0; rb_stat_data[h-1].count=0; return 1; }
        static int rb_stat_data_destroy(int h) { if(!rb_stat_valid(h))return 0; rb_stat_data[h-1].active=0; rb_stat_data[h-1].count=0; return 1; }
        static int rb_stat_copy_sorted(int h,double *out) { if(!rb_stat_valid(h)||rb_stat_data[h-1].count==0)return 0; int n=rb_stat_data[h-1].count; memcpy(out,rb_stat_data[h-1].values,(size_t)n*sizeof(double)); for(int i=1;i<n;i++){double v=out[i];int j=i;while(j>0&&out[j-1]>v){out[j]=out[j-1];j--;}out[j]=v;} return n; }
        static double rb_stat_mean(int h) { if(!rb_stat_valid(h)||!rb_stat_data[h-1].count)return NAN; double m=0;int n=rb_stat_data[h-1].count;for(int i=0;i<n;i++)m+=rb_stat_data[h-1].values[i]/n;return m; }
        static double rb_stat_quantile_sorted(double *v,int n,double q) { if(n<=0||q<0||q>1||!isfinite(q))return NAN; double p=q*(n-1);int lo=(int)p,hi=lo+1<n?lo+1:lo;return v[lo]+(p-lo)*(v[hi]-v[lo]); }
        static double rb_stat_median(int h) { double v[RB_STAT_CAPACITY];int n=rb_stat_copy_sorted(h,v);return n?rb_stat_quantile_sorted(v,n,0.5):NAN; }
        static double rb_stat_mode(int h) { double v[RB_STAT_CAPACITY];int n=rb_stat_copy_sorted(h,v);if(!n)return NAN;double best=v[0];int bestc=1;for(int i=0;i<n;){int j=i+1;while(j<n&&v[j]==v[i])j++;if(j-i>bestc){best=v[i];bestc=j-i;}i=j;}return best; }
        static double rb_stat_trimmed_mean(int h,double p) { double v[RB_STAT_CAPACITY];int n=rb_stat_copy_sorted(h,v);if(!n||p<0||p>=0.5)return NAN;int trim=(int)floor(p*n);if(2*trim>=n)return NAN;double m=0;for(int i=trim;i<n-trim;i++)m+=v[i]/(n-2*trim);return m; }
        static double rb_stat_variance(int h,int sample) { if(!rb_stat_valid(h))return NAN;int n=rb_stat_data[h-1].count;if(n<1||(sample&&n<2))return NAN;double mean=0,m2=0;for(int i=0;i<n;i++){double x=rb_stat_data[h-1].values[i],d=x-mean;mean+=d/(i+1);m2+=d*(x-mean);}return m2/(sample?n-1:n); }
        static double rb_stat_std_dev(int h,int sample) { double v=rb_stat_variance(h,sample);return v>=0?sqrt(v):NAN; }
        static double rb_stat_quantile(int h,double q) { double v[RB_STAT_CAPACITY];int n=rb_stat_copy_sorted(h,v);return n?rb_stat_quantile_sorted(v,n,q):NAN; }
        static double rb_stat_percentile(int h,double p) { return rb_stat_quantile(h,p/100.0); }
        static double rb_stat_iqr(int h) { return rb_stat_quantile(h,0.75)-rb_stat_quantile(h,0.25); }
        static double rb_stat_skewness(int h) { if(!rb_stat_valid(h))return NAN;int n=rb_stat_data[h-1].count;if(n<3)return NAN;double m=rb_stat_mean(h),s2=0,s3=0;for(int i=0;i<n;i++){double d=rb_stat_data[h-1].values[i]-m;s2+=d*d;s3+=d*d*d;}double g=(s3/n)/pow(s2/n,1.5);return sqrt((double)n*(n-1))/(n-2)*g; }
        static double rb_stat_kurtosis(int h) { if(!rb_stat_valid(h))return NAN;int n=rb_stat_data[h-1].count;if(n<4)return NAN;double m=rb_stat_mean(h),s2=0,s4=0;for(int i=0;i<n;i++){double d=rb_stat_data[h-1].values[i]-m;s2+=d*d;s4+=d*d*d*d;}double g=(s4/n)/((s2/n)*(s2/n))-3;return ((double)(n-1)/((n-2)*(n-3)))*((n+1)*g+6); }
        static int rb_stat_pair(int x,int y) { return rb_stat_valid(x)&&rb_stat_valid(y)&&rb_stat_data[x-1].count==rb_stat_data[y-1].count&&rb_stat_data[x-1].count>0?rb_stat_data[x-1].count:0; }
        static double rb_stat_covariance(int x,int y,int sample) { int n=rb_stat_pair(x,y);if(!n||(sample&&n<2))return NAN;double mx=rb_stat_mean(x),my=rb_stat_mean(y),s=0;for(int i=0;i<n;i++)s+=(rb_stat_data[x-1].values[i]-mx)*(rb_stat_data[y-1].values[i]-my);return s/(sample?n-1:n); }
        static double rb_stat_pearson(int x,int y) { double c=rb_stat_covariance(x,y,0),a=rb_stat_variance(x,0),b=rb_stat_variance(y,0);return a>0&&b>0?c/sqrt(a*b):NAN; }
        static void rb_stat_ranks(int h,double *r) { int n=rb_stat_data[h-1].count;for(int i=0;i<n;i++){int less=0,equal=0;double x=rb_stat_data[h-1].values[i];for(int j=0;j<n;j++){double y=rb_stat_data[h-1].values[j];if(y<x)less++;else if(y==x)equal++;}r[i]=less+(equal+1)/2.0;} }
        static double rb_stat_spearman(int x,int y) { int n=rb_stat_pair(x,y);if(n<2)return NAN;double rx[RB_STAT_CAPACITY],ry[RB_STAT_CAPACITY],mx=0,my=0;rb_stat_ranks(x,rx);rb_stat_ranks(y,ry);for(int i=0;i<n;i++){mx+=rx[i]/n;my+=ry[i]/n;}double c=0,a=0,b=0;for(int i=0;i<n;i++){double dx=rx[i]-mx,dy=ry[i]-my;c+=dx*dy;a+=dx*dx;b+=dy*dy;}return a>0&&b>0?c/sqrt(a*b):NAN; }
        static int rb_stat_linear_regression(int x,int y) { int n=rb_stat_pair(x,y);if(n<2)return 0;double mx=rb_stat_mean(x),my=rb_stat_mean(y),xx=0,xy=0,yy=0;for(int i=0;i<n;i++){double dx=rb_stat_data[x-1].values[i]-mx,dy=rb_stat_data[y-1].values[i]-my;xx+=dx*dx;xy+=dx*dy;yy+=dy*dy;}if(xx<=0)return 0;rb_stat_result_slope=xy/xx;rb_stat_result_intercept=my-rb_stat_result_slope*mx;rb_stat_result_r2=yy>0?xy*xy/(xx*yy):1;return 1; }
        static double rb_stat_regression_slope(void){return rb_stat_result_slope;}
        static double rb_stat_regression_intercept(void){return rb_stat_result_intercept;}
        static double rb_stat_regression_r_squared(void){return rb_stat_result_r2;}
        static int rb_stat_solve(double a[9][10],int n,double *out) { for(int i=0;i<n;i++){int p=i;for(int j=i+1;j<n;j++)if(fabs(a[j][i])>fabs(a[p][i]))p=j;if(fabs(a[p][i])<1e-14)return 0;if(p!=i)for(int k=i;k<=n;k++){double t=a[i][k];a[i][k]=a[p][k];a[p][k]=t;}double d=a[i][i];for(int k=i;k<=n;k++)a[i][k]/=d;for(int j=0;j<n;j++)if(j!=i){d=a[j][i];for(int k=i;k<=n;k++)a[j][k]-=d*a[i][k];}}for(int i=0;i<n;i++)out[i]=a[i][n];return 1; }
        static int rb_stat_poly_fit(int x,int y,int degree) { int n=rb_stat_pair(x,y);if(degree<0||degree>8||n<=degree)return 0;double mat[9][10]={{0}};for(int i=0;i<n;i++){double powers[17];powers[0]=1;for(int j=1;j<=2*degree;j++)powers[j]=powers[j-1]*rb_stat_data[x-1].values[i];for(int r=0;r<=degree;r++){for(int c=0;c<=degree;c++)mat[r][c]+=powers[r+c];mat[r][degree+1]+=rb_stat_data[y-1].values[i]*powers[r];}}double out[9];if(!rb_stat_solve(mat,degree+1,out))return 0;memcpy(rb_stat_poly,out,(size_t)(degree+1)*sizeof(double));rb_stat_poly_degree=degree;return 1; }
        static double rb_stat_poly_coefficient(int i){return i>=0&&i<=rb_stat_poly_degree?rb_stat_poly[i]:NAN;}
        static const char *rb_stat_cursor; static double rb_stat_x; static double rb_stat_params[8]; static int rb_stat_expr_error;
        static void rb_stat_skip(void){while(*rb_stat_cursor==' '||*rb_stat_cursor=='\t')rb_stat_cursor++;}
        static double rb_stat_expr_parse(int min_precedence){rb_stat_skip();double value;if(*rb_stat_cursor=='+'||*rb_stat_cursor=='-'){char sign=*rb_stat_cursor++;value=rb_stat_expr_parse(30);if(sign=='-')value=-value;}else if(*rb_stat_cursor=='('){rb_stat_cursor++;value=rb_stat_expr_parse(0);rb_stat_skip();if(*rb_stat_cursor==')')rb_stat_cursor++;else rb_stat_expr_error=1;}else if((*rb_stat_cursor>='0'&&*rb_stat_cursor<='9')||*rb_stat_cursor=='.'){char *end;value=strtod(rb_stat_cursor,&end);if(end==rb_stat_cursor){rb_stat_expr_error=1;return 0;}rb_stat_cursor=end;}else if((*rb_stat_cursor>='A'&&*rb_stat_cursor<='Z')||(*rb_stat_cursor>='a'&&*rb_stat_cursor<='z')){char id[16];int length=0;while(((*rb_stat_cursor>='A'&&*rb_stat_cursor<='Z')||(*rb_stat_cursor>='a'&&*rb_stat_cursor<='z'))&&length<15)id[length++]=(char)toupper((unsigned char)*rb_stat_cursor++);id[length]=0;if(!strcmp(id,"X"))value=rb_stat_x;else if(length==1&&id[0]>='A'&&id[0]<='H')value=rb_stat_params[id[0]-'A'];else{rb_stat_skip();double argument;if(*rb_stat_cursor=='('){rb_stat_cursor++;argument=rb_stat_expr_parse(0);rb_stat_skip();if(*rb_stat_cursor==')')rb_stat_cursor++;else rb_stat_expr_error=1;}else argument=rb_stat_expr_parse(30);if(!strcmp(id,"EXP"))value=exp(argument);else if(!strcmp(id,"LOG")||!strcmp(id,"LN"))value=log(argument);else if(!strcmp(id,"SIN"))value=sin(argument);else if(!strcmp(id,"COS"))value=cos(argument);else if(!strcmp(id,"SQRT"))value=sqrt(argument);else if(!strcmp(id,"ABS"))value=fabs(argument);else{rb_stat_expr_error=1;return 0;}}}else{rb_stat_expr_error=1;return 0;}for(;;){rb_stat_skip();char op=*rb_stat_cursor;int precedence=op=='+'||op=='-'?10:op=='*'||op=='/'?20:op=='^'?30:-1;if(precedence<min_precedence)return value;rb_stat_cursor++;double right=rb_stat_expr_parse(precedence+(op=='^'?0:1));if(op=='/'&&right==0){rb_stat_expr_error=1;return 0;}if(op=='+')value+=right;else if(op=='-')value-=right;else if(op=='*')value*=right;else if(op=='/')value/=right;else value=pow(value,right);}}
        static double rb_stat_eval(const char *expr,double x,const double *p,int np){rb_stat_cursor=expr;rb_stat_x=x;rb_stat_expr_error=0;for(int i=0;i<8;i++)rb_stat_params[i]=i<np?p[i]:0;double v=rb_stat_expr_parse(0);rb_stat_skip();return rb_stat_expr_error||*rb_stat_cursor||!isfinite(v)?NAN:v;}
        static double rb_stat_curve_sse(const char *e,int x,int y,const double *p,int np){double s=0;int n=rb_stat_pair(x,y);for(int i=0;i<n;i++){double f=rb_stat_eval(e,rb_stat_data[x-1].values[i],p,np);if(!isfinite(f))return INFINITY;double d=rb_stat_data[y-1].values[i]-f;s+=d*d;}return s;}
        static int rb_stat_curve_fit(const char *e,int x,int y,int np){int n=rb_stat_pair(x,y);if(!e||np<1||np>8||n<=np)return 0;double p[8]={1},lambda=1e-3,sse=rb_stat_curve_sse(e,x,y,p,np);if(!isfinite(sse))return 0;for(int it=0;it<100;it++){double normal[9][10]={{0}};for(int i=0;i<n;i++){double xv=rb_stat_data[x-1].values[i],base=rb_stat_eval(e,xv,p,np),jac[8];for(int j=0;j<np;j++){double old=p[j],step=1e-6*(fabs(old)+1);p[j]=old+step;double hi=rb_stat_eval(e,xv,p,np);p[j]=old-step;double lo=rb_stat_eval(e,xv,p,np);p[j]=old;jac[j]=(hi-lo)/(2*step);}double r=rb_stat_data[y-1].values[i]-base;for(int a=0;a<np;a++){for(int b=0;b<np;b++)normal[a][b]+=jac[a]*jac[b];normal[a][np]+=jac[a]*r;}}for(int j=0;j<np;j++)normal[j][j]+=lambda*(normal[j][j]+1e-9);double delta[8];if(!rb_stat_solve(normal,np,delta))break;double candidate[8];for(int j=0;j<np;j++)candidate[j]=p[j]+delta[j];double next=rb_stat_curve_sse(e,x,y,candidate,np);if(next<sse){memcpy(p,candidate,(size_t)np*sizeof(double));if(fabs(sse-next)<1e-12*(sse+1))break;sse=next;lambda=fmax(lambda/3,1e-12);}else lambda=fmin(lambda*10,1e12);}memcpy(rb_stat_curve,p,(size_t)np*sizeof(double));rb_stat_curve_count=np;return 1;}
        static double rb_stat_curve_parameter(int i){return i>=0&&i<rb_stat_curve_count?rb_stat_curve[i]:NAN;}
        static double rb_stat_interpolate(int x,int y,double at,int cubic){int n=rb_stat_pair(x,y);if(n<2||!isfinite(at))return NAN;double *xs=rb_stat_data[x-1].values,*ys=rb_stat_data[y-1].values;for(int i=1;i<n;i++)if(xs[i]<=xs[i-1])return NAN;int k=0;if(at<=xs[0])k=0;else if(at>=xs[n-1])k=n-2;else while(k<n-2&&xs[k+1]<at)k++;double h=xs[k+1]-xs[k],t=(at-xs[k])/h;if(!cubic)return ys[k]+t*(ys[k+1]-ys[k]);double second[RB_STAT_CAPACITY]={0},u[RB_STAT_CAPACITY]={0};for(int i=1;i<n-1;i++){double sig=(xs[i]-xs[i-1])/(xs[i+1]-xs[i-1]),p=sig*second[i-1]+2;second[i]=(sig-1)/p;u[i]=(6*((ys[i+1]-ys[i])/(xs[i+1]-xs[i])-(ys[i]-ys[i-1])/(xs[i]-xs[i-1]))/(xs[i+1]-xs[i-1])-sig*u[i-1])/p;}for(int i=n-2;i>=0;i--)second[i]=second[i]*second[i+1]+u[i];double a=(xs[k+1]-at)/h,b=(at-xs[k])/h;return a*ys[k]+b*ys[k+1]+((a*a*a-a)*second[k]+(b*b*b-b)*second[k+1])*h*h/6;}
        static double rb_stat_gamma_p(double a,double x){if(a<=0||x<0)return NAN;if(x==0)return 0;if(x<a+1){double sum=1/a,del=sum,ap=a;for(int i=0;i<200;i++){del*=x/++ap;sum+=del;if(fabs(del)<fabs(sum)*1e-14)break;}return sum*exp(-x+a*log(x)-lgamma(a));}double b=x+1-a,c=1e300,d=1/b,h=d;for(int i=1;i<200;i++){double an=-i*(i-a);b+=2;d=an*d+b;if(fabs(d)<1e-300)d=1e-300;c=b+an/c;if(fabs(c)<1e-300)c=1e-300;d=1/d;double q=d*c;h*=q;if(fabs(q-1)<1e-14)break;}return 1-exp(-x+a*log(x)-lgamma(a))*h;}
        static double rb_stat_beta_cf(double a,double b,double x){double qab=a+b,qap=a+1,qam=a-1,c=1,d=1-qab*x/qap;if(fabs(d)<1e-300)d=1e-300;d=1/d;double h=d;for(int m=1;m<=200;m++){int m2=2*m;double aa=m*(b-m)*x/((qam+m2)*(a+m2));d=1+aa*d;if(fabs(d)<1e-300)d=1e-300;c=1+aa/c;if(fabs(c)<1e-300)c=1e-300;d=1/d;h*=d*c;aa=-(a+m)*(qab+m)*x/((a+m2)*(qap+m2));d=1+aa*d;if(fabs(d)<1e-300)d=1e-300;c=1+aa/c;if(fabs(c)<1e-300)c=1e-300;d=1/d;double del=d*c;h*=del;if(fabs(del-1)<3e-14)break;}return h;}
        static double rb_stat_beta_i(double a,double b,double x){if(x<=0)return 0;if(x>=1)return 1;double bt=exp(lgamma(a+b)-lgamma(a)-lgamma(b)+a*log(x)+b*log1p(-x));return x<(a+1)/(a+b+2)?bt*rb_stat_beta_cf(a,b,x)/a:1-bt*rb_stat_beta_cf(b,a,1-x)/b;}
        static double rb_stat_t_cdf(double t,double df){double x=df/(df+t*t),v=0.5*rb_stat_beta_i(df/2,0.5,x);return t>=0?1-v:v;}
        static double rb_stat_t_test(int a,int b){if(!rb_stat_valid(a)||!rb_stat_valid(b))return NAN;int n=rb_stat_data[a-1].count,m=rb_stat_data[b-1].count;if(n<2||m<2)return NAN;double va=rb_stat_variance(a,1),vb=rb_stat_variance(b,1),se=sqrt(va/n+vb/m);if(se==0)return NAN;double t=(rb_stat_mean(a)-rb_stat_mean(b))/se,den=(va/n)*(va/n)/(n-1)+(vb/m)*(vb/m)/(m-1),df=(va/n+vb/m)*(va/n+vb/m)/den;rb_stat_result_p=2*(1-rb_stat_t_cdf(fabs(t),df));return t;}
        static double rb_stat_t_test_p_value(void){return rb_stat_result_p;}
        static double rb_stat_chi_square_test(int obs,int exp){int n=rb_stat_pair(obs,exp);if(!n)return NAN;double x=0;for(int i=0;i<n;i++){double e=rb_stat_data[exp-1].values[i],o=rb_stat_data[obs-1].values[i];if(e<=0)return NAN;x+=(o-e)*(o-e)/e;}rb_stat_result_p=1-rb_stat_gamma_p((n-1)/2.0,x/2);return x;}
        static double rb_stat_chi_square_p_value(void){return rb_stat_result_p;}
        static double rb_stat_pdf(int d,double x,double a,double b){if(isnan(x)||!isfinite(a)||!isfinite(b))return NAN;if(d==STAT_NORMAL){if(b<=0)return NAN;double z=(x-a)/b;return exp(-z*z/2)/(b*sqrt(2*3.14159265358979323846));}if(d==STAT_BINOMIAL){if(a<0||a>INT_MAX||a!=floor(a)||b<0||b>1)return NAN;if(!isfinite(x)||x<0||x>a||x!=floor(x))return 0;int n=(int)a,k=(int)x;if(b==0)return k==0?1:0;if(b==1)return k==n?1:0;return exp(lgamma(n+1)-lgamma(k+1)-lgamma(n-k+1)+k*log(b)+(n-k)*log1p(-b));}if(d==STAT_POISSON){if(a<0)return NAN;if(!isfinite(x)||x<0||x!=floor(x))return 0;if(a==0)return x==0?1:0;return exp(-a+x*log(a)-lgamma(x+1));}return NAN;}
        static double rb_stat_cdf(int d,double x,double a,double b){if(isnan(x)||!isfinite(a)||!isfinite(b))return NAN;if(d==STAT_NORMAL){if(b<=0)return NAN;return 0.5*erfc(-(x-a)/(b*sqrt(2)));}if(d==STAT_BINOMIAL){if(a<0||a>INT_MAX||a!=floor(a)||b<0||b>1)return NAN;if(x<0)return 0;int n=(int)a;if(x>=n)return 1;int k=(int)floor(x);return rb_stat_beta_i(n-k,k+1,1-b);}if(d==STAT_POISSON){if(a<0)return NAN;if(x<0)return 0;if(x==INFINITY)return 1;return 1-rb_stat_gamma_p(floor(x)+1,a);}return NAN;}
        static double rb_stat_ppf(int d,double p,double a,double b){if(!isfinite(p)||!isfinite(a)||!isfinite(b)||p<0||p>1)return NAN;if(d==STAT_NORMAL){if(b<=0)return NAN;if(p==0)return -INFINITY;if(p==1)return INFINITY;double lo=a-12*b,hi=a+12*b;for(int i=0;i<100;i++){double mid=(lo+hi)/2;if(rb_stat_cdf(d,mid,a,b)<p)lo=mid;else hi=mid;}return (lo+hi)/2;}if(d==STAT_BINOMIAL){if(a<0||a>INT_MAX||a!=floor(a)||b<0||b>1)return NAN;int lo=0,hi=(int)a;while(lo<hi){int mid=lo+(hi-lo)/2;if(rb_stat_cdf(d,mid,a,b)<p)lo=mid+1;else hi=mid;}return lo;}if(d==STAT_POISSON){if(a<0)return NAN;if(a==0)return 0;if(p==1)return INFINITY;int lo=0,hi=1;while(rb_stat_cdf(d,hi,a,0)<p&&hi<INT_MAX){hi=hi>INT_MAX/2?INT_MAX:hi*2;}if(rb_stat_cdf(d,hi,a,0)<p)return NAN;while(lo<hi){int mid=lo+(hi-lo)/2;if(rb_stat_cdf(d,mid,a,0)<p)lo=mid+1;else hi=mid;}return lo;}return NAN;}
        static uint32_t rb_stat_random(void){rb_stat_rng^=rb_stat_rng>>12;rb_stat_rng^=rb_stat_rng<<25;rb_stat_rng^=rb_stat_rng>>27;return (uint32_t)((rb_stat_rng*UINT64_C(2685821657736338717))>>32);}
        static int rb_stat_sample(int source,int count,int replace){if(!rb_stat_valid(source)||count<0||count>RB_STAT_CAPACITY||(!replace&&count>rb_stat_data[source-1].count))return 0;int n=rb_stat_data[source-1].count;if(count>0&&n==0)return 0;int h=rb_stat_data_create();if(!h)return 0;if(replace){for(int i=0;i<count;i++){int k=(int)(rb_stat_random()%(uint32_t)n);rb_stat_data[h-1].values[i]=rb_stat_data[source-1].values[k];}}else{double pool[RB_STAT_CAPACITY];memcpy(pool,rb_stat_data[source-1].values,(size_t)n*sizeof(double));for(int i=0;i<count;i++){int k=i+(int)(rb_stat_random()%(uint32_t)(n-i));double t=pool[i];pool[i]=pool[k];pool[k]=t;rb_stat_data[h-1].values[i]=pool[i];}}rb_stat_data[h-1].count=count;return h;}
        static int rb_stat_moving_average(int source,int window){if(!rb_stat_valid(source)||window<1||window>rb_stat_data[source-1].count)return 0;int h=rb_stat_data_create();if(!h)return 0;int n=rb_stat_data[source-1].count;double sum=0;for(int i=0;i<n;i++){sum+=rb_stat_data[source-1].values[i];if(i>=window)sum-=rb_stat_data[source-1].values[i-window];if(i>=window-1)rb_stat_data[h-1].values[rb_stat_data[h-1].count++]=sum/window;}return h;}
        static double rb_stat_autocorrelation(int h,int lag){if(!rb_stat_valid(h))return NAN;int n=rb_stat_data[h-1].count;if(lag<0||lag>=n)return NAN;double m=rb_stat_mean(h),den=0,num=0;for(int i=0;i<n;i++){double d=rb_stat_data[h-1].values[i]-m;den+=d*d;if(i>=lag)num+=d*(rb_stat_data[h-1].values[i-lag]-m);}return den>0?num/den:NAN;}
        static int rb_stat_quadratic(double a,double b,double c){rb_stat_quadratic_count=0;if(!isfinite(a)||!isfinite(b)||!isfinite(c))return 0;if(a==0){if(b==0)return 0;rb_stat_roots[0]=-c/b;rb_stat_quadratic_count=1;return 1;}double d=b*b-4*a*c;if(d<0)return 0;if(d==0){rb_stat_roots[0]=-b/(2*a);rb_stat_quadratic_count=1;return 1;}double q=-0.5*(b+copysign(sqrt(d),b));double r1=q/a,r2=c/q;if(r1>r2){double t=r1;r1=r2;r2=t;}rb_stat_roots[0]=r1;rb_stat_roots[1]=r2;rb_stat_quadratic_count=2;return 2;}
        static double rb_stat_quadratic_root(int i){return i>=0&&i<rb_stat_quadratic_count?rb_stat_roots[i]:NAN;}
        """;
}
