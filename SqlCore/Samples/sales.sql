STREAM sales FROM STDIN FORMAT CSV HEADER (region TEXT, product TEXT, quantity INTEGER, revenue REAL);

DECLARE threshold REAL;
SET threshold = 100;
IF threshold > 0 THEN
	PRINT 'Sales summary';
ELSE
	PRINT 'No sales';
END IF;

SELECT region AS region, SUM(revenue) AS revenue_total
FROM sales
WHERE quantity > 0
GROUP BY region
HAVING revenue_total > threshold
ORDER BY revenue_total DESC
LIMIT 10
TO STDOUT FORMAT CSV HEADER;
